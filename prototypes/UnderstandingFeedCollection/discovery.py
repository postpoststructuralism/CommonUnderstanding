"""Sample GDELT GKG metadata without fetching articles, storing excerpts or publishing drafts."""
import argparse
import io
import re
import sqlite3
import sys
import zipfile
from contextlib import closing
from datetime import UTC, datetime, timedelta
from pathlib import Path
from urllib.parse import urlsplit

from collector import PublicHTTPS

# Curated reporting domains, not necessarily independent owners or voices.
REGIONS = {
    'Africa': 'myjoyonline.com blueprint.ng the-star.co.ke standardmedia.co.ke businessday.co.za premiumtimesng.com punchng.com nation.africa dailymaverick.co.za thecitizen.co.tz news24.com africanews.com vanguardngr.com monitor.co.ug',
    'Asia': 'theshillongtimes.com tribuneindia.com orissapost.com srilankamirror.com thehindu.com indianexpress.com dawn.com chinadaily.com.cn gorkhapatraonline.com ratopati.com antaranews.com ekantipur.com milliyet.com.tr ltn.com.tw newstomato.com udn.com dantri.com.vn donga.com prachatai.com zaobao.com.sg asahi.com vnexpress.net thanhnien.vn pts.org.tw kbs.co.kr',
    'Europe': 'thenational.scot heraldscotland.com dw.com ladepeche.fr heraldo.es elconfidencial.com leparisien.fr blesk.cz delo.si dn.se vg.no deutschlandfunk.de ilmessaggero.it vf.is jyllands-posten.dk bfmtv.com bbc.com theguardian.com lemonde.fr',
    'Latin America and Caribbean': 'listindiario.com elchubut.com.ar diariodaregiao.com.br laestrella.com.pa ambito.com mdzol.com prensalibre.com razon.com.mx eltiempo.com ojo.pe panamericana.pe eluniversal.com.mx latercera.com larepublica.pe clarin.com',
    'North America': 'twincities.com westseattleblog.com thegazette.com chicagotribune.com bangordailynews.com wnyc.org wxxinews.org winnipegsun.com nola.com aspenpublicradio.org wfsu.org cbc.ca npr.org nytimes.com',
    'Oceania': 'fijisun.com.fj theage.com.au sbs.com.au afr.com southernhighlandnews.com.au brisbanetimes.com.au rnz.co.nz abc.net.au smh.com.au nzherald.co.nz stuff.co.nz fijitimes.com.fj',
}
DOMAINS = {domain: region for region, values in REGIONS.items() for domain in values.split()}
HOST = 'data.gdeltproject.org'
THEMES = re.compile(r'[A-Z][A-Z0-9_]{1,80}')


def download(filename, limit):
    with closing(PublicHTTPS(HOST, timeout=18)) as conn:
        conn.request('GET', '/gdeltv2/' + filename, headers={'User-Agent': 'UnderstandingFeedPilot/1.0'})
        with conn.getresponse() as response:
            if response.status != 200:
                raise ValueError(f'GDELT HTTP {response.status}')
            data = response.read(limit + 1)
            if len(data) > limit:
                raise ValueError('GDELT size limit exceeded')
            return data


def extract(data, filename, now):
    with zipfile.ZipFile(io.BytesIO(data)) as archive:
        if len(archive.infolist()) != 1 or archive.infolist()[0].file_size > 96 * 1024 * 1024:
            raise ValueError('Unexpected GKG archive')
        with archive.open(filename[:-4]) as stream:
            while line := stream.readline(1024 * 1024 + 1):
                if len(line) > 1024 * 1024:
                    raise ValueError('Oversized GKG row')
                fields = line.decode('utf-8', 'replace').split('\t', 8)
                if len(fields) < 9 or fields[2] != '1' or fields[3] not in DOMAINS:
                    continue
                domain, url = fields[3:5]
                try:
                    parsed = urlsplit(url)
                    seen = datetime.strptime(fields[1], '%Y%m%d%H%M%S').replace(tzinfo=UTC)
                except ValueError:
                    continue
                if (len(url) > 2048 or parsed.scheme not in ('http', 'https') or parsed.username is not None
                        or not parsed.hostname or not (parsed.hostname == domain or parsed.hostname.endswith('.' + domain))
                        or not now - timedelta(days=7) <= seen <= now + timedelta(minutes=15)):
                    continue
                themes = [term for term in fields[7].split(';') if THEMES.fullmatch(term)][:12]
                yield domain, parsed._replace(query='', fragment='').geturl(), seen.isoformat(), ';'.join(themes)


def collect(db, now, get=download):
    db.execute('CREATE TABLE IF NOT EXISTS indexed_reports(domain TEXT, url TEXT PRIMARY KEY, seen TEXT, themes TEXT)')
    db.execute('CREATE TABLE IF NOT EXISTS discovery_checks(channel TEXT PRIMARY KEY, checked TEXT, archive TEXT)')
    with db:
        db.execute('DELETE FROM indexed_reports WHERE seen < ?', ((now - timedelta(days=7)).isoformat(),))
    failed = False
    for channel, marker in [('lastupdate.txt', ''), ('lastupdate-translation.txt', 'translation.')]:
        last = db.execute('SELECT checked,archive FROM discovery_checks WHERE channel=?', (channel,)).fetchone()
        if last and datetime.fromisoformat(last[0]) > now - timedelta(hours=3):
            continue
        try:
            listing = get(channel, 8192).decode('ascii')
            match = re.search(r'https?://data\.gdeltproject\.org/gdeltv2/(\d{14}\.' + re.escape(marker) + r'gkg\.csv\.zip)\s*$', listing, re.M)
            if not match:
                raise ValueError('No matching GKG update')
            name = match[1]
            with db:
                if not last or last[1] != name:
                    archive = get(name, 24 * 1024 * 1024)
                    db.executemany('INSERT OR IGNORE INTO indexed_reports VALUES (?,?,?,?)', extract(archive, name, now))
                db.execute('INSERT OR REPLACE INTO discovery_checks VALUES (?,?,?)', (channel, now.isoformat(), name))
        except (OSError, ValueError, KeyError, zipfile.BadZipFile) as error:
            failed = True
            print(f'{channel}: {type(error).__name__}', file=sys.stderr)
    return int(failed)


TOPIC_TAGS = {
    'Public policy': {'EPU_POLICY', 'EPU_POLICY_GOVERNMENT', 'GENERAL_GOVERNMENT'},
    'Environment': {'UNGP_FORESTS_RIVERS_OCEANS', 'ENV_CLIMATECHANGE', 'ENV_POLLUTION'},
    'Health': {'GENERAL_HEALTH', 'MEDICAL', 'WB_621_HEALTH_NUTRITION_AND_POPULATION'},
    'Education': {'EDUCATION'},
    'Transport': {'WB_135_TRANSPORT'},
    'Digital government': {'WB_678_DIGITAL_GOVERNMENT'},
}


def topic_signals(db, now):
    if not db.execute("SELECT 1 FROM sqlite_master WHERE name='indexed_reports'").fetchone():
        return []
    windows = [{}, {}]
    for domain, seen, tags in db.execute('SELECT domain,seen,themes FROM indexed_reports WHERE seen >= ?',
                                         ((now - timedelta(days=2)).isoformat(),)):
        age = now - datetime.fromisoformat(seen)
        if domain not in DOMAINS or not timedelta(0) <= age < timedelta(days=2):
            continue
        groups = windows[age.days]
        groups.setdefault('All sampled domains', set()).add(domain)
        labels = set(tags.split(';'))
        for topic, selected in TOPIC_TAGS.items():
            if labels & selected:
                groups.setdefault(topic, set()).add(domain)
    return [dict(topic=topic, recent=len(windows[0].get(topic, ())), prior=len(windows[1].get(topic, ())))
            for topic in ['All sampled domains', *TOPIC_TAGS] if any(topic in w for w in windows)]


def metrics(db, now):
    if not db.execute("SELECT 1 FROM sqlite_master WHERE name='indexed_reports'").fetchone():
        return []
    return [dict(domain=domain, region=DOMAINS[domain], references=count, lastSeen=seen)
            for domain, count, seen in db.execute('''SELECT domain,count(*),max(seen) FROM indexed_reports
            WHERE seen>=? GROUP BY domain ORDER BY domain''', ((now - timedelta(days=7)).isoformat(),)) if domain in DOMAINS]


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--db', type=Path, required=True)
    args = parser.parse_args()
    with closing(sqlite3.connect(args.db.resolve(strict=True).as_uri() + '?mode=rw', uri=True)) as db:
        now = datetime.now(UTC)
        result = collect(db, now)
        print('GDELT distinct indexed reporting domains:', len(metrics(db, now)))
        sys.exit(result)
