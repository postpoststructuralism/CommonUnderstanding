const { execFileSync } = require('node:child_process');
const { readFileSync } = require('node:fs');
const { mkdtemp, readFile, rm, rmdir } = require('node:fs/promises');
const http = require('node:http');
const { tmpdir } = require('node:os');
const path = require('node:path');

const editorial = path.join(__dirname, '..', 'UnderstandingFeedPilot');
const routes = new Map([
  ['/', [path.join(__dirname, 'dashboard.html'), 'text/html']],
  ['/dashboard.js', [path.join(__dirname, 'dashboard.js'), 'text/javascript']],
  ['/editorial', [path.join(editorial, 'index.html'), 'text/html']],
  ['/pilot.css', [path.join(editorial, 'pilot.css'), 'text/css']],
  ['/pilot.js', [path.join(editorial, 'pilot.js'), 'text/javascript']],
  ['/stories.json', [path.join(editorial, 'stories.json'), 'application/json']],
]);

function buildSnapshot(work) {
  const db = path.join(work, 'fixture.sqlite');
  const snapshot = path.join(work, 'snapshot.json');
  const run = (script, args) => execFileSync('python', ['-B', path.join(__dirname, script), ...args], {
    stdio: 'inherit', timeout: 30_000,
  });
  run('collector.py', ['--once', '--catalog', path.join(__dirname, 'fixtures', 'catalog.csv'),
    '--db', db, '--pairs', path.join(work, 'pairs.csv')]);
  run('analysis.py', ['--db', db, '--fixture', '--output', snapshot]);
  const revision = JSON.parse(readFileSync(snapshot, 'utf8')).status.currentRevisions
    .find(({ state }) => state === 'awaitingReview');
  if (revision) {
    // Seed one explicitly simulated review so both display states can be demonstrated.
    run('analysis.py', ['--db', db, '--fixture', '--approve', revision.revisionId, '--output', snapshot]);
  }
  return readFileSync(snapshot);
}

function createDemoServer(snapshot, port) {
  return http.createServer(async (request, response) => {
    if (request.headers.host !== `127.0.0.1:${port}`) {
      response.writeHead(403).end();
      return;
    }
    const route = request.url.split('?')[0];
    const asset = routes.get(route);
    if (!['GET', 'HEAD'].includes(request.method) || (!asset && route !== '/snapshot.json')) {
      response.writeHead(404).end();
      return;
    }
    response.setHeader('Cache-Control', 'no-store');
    response.setHeader('X-Content-Type-Options', 'nosniff');
    response.setHeader('Content-Security-Policy', "default-src 'none'; script-src 'self'; style-src 'self'; connect-src 'self'; frame-ancestors 'none'; form-action 'none'; base-uri 'none'");
    try {
      let [body, type] = asset ? [await readFile(asset[0]), asset[1]] : [snapshot, 'application/json'];
      if (route === '/editorial') {
        body = body.toString('utf8').replace('<h1>The Understanding Feed</h1>',
          '<h1>The Understanding Feed</h1><p><a href="/">Back to the collection demo</a></p>');
      }
      response.writeHead(200, { 'Content-Type': `${type}; charset=utf-8` });
      response.end(request.method === 'HEAD' ? undefined : body);
    } catch (error) {
      console.error(error);
      response.writeHead(500).end('Demo asset unavailable. Check the local installation.');
    }
  });
}

async function main() {
  const port = Number(process.argv[2] ?? 4174);
  if (!Number.isInteger(port) || port < 1024 || port > 65535) throw new Error('Use a port between 1024 and 65535.');
  const work = await mkdtemp(path.join(tmpdir(), 'understanding-feed-demo-'));
  let snapshot;
  try {
    snapshot = buildSnapshot(work);
  } finally {
    await Promise.all(['fixture.sqlite', 'fixture.sqlite-journal', 'pairs.csv', 'snapshot.json']
      .map(file => rm(path.join(work, file), { force: true })));
    await rmdir(work);
  }
  const server = createDemoServer(snapshot, port);
  server.on('error', error => {
    console.error(`Could not start the local demo: ${error.message}`);
    process.exitCode = 1;
  });
  server.listen(port, '127.0.0.1', () => console.log(`Understanding Feed demo: http://127.0.0.1:${port}/ (Ctrl+C to stop)`));
}

if (require.main === module) main().catch(error => {
  console.error(`Demo failed: ${error.message}`);
  process.exitCode = 1;
});
