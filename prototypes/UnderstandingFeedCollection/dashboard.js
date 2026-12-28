'use strict';

const get = id => document.getElementById(id);

function element(tag, value) {
    const node = document.createElement(tag);
    node.textContent = value;
    node.dir = 'auto';
    return node;
}

function renderEvent(event, review, activeButton, moveFocus) {
    get('event-heading').textContent = event.title;
    get('event-place').textContent = event.place;
    get('event-summary').textContent = event.summary;
    get('event-review').textContent = review === 'approved' ? 'Simulated review complete' :
        review === 'awaitingReview' ? 'Awaiting review · Source metadata only' : 'Analysis pending';
    get('event-question').textContent = event.question;
    get('event-bridge').textContent = event.bridge;
    get('event-branches').replaceChildren(...event.branches.map(branch => element('li', branch)));
    get('event-sources').replaceChildren(...event.sources.map(source => {
        const card = element('li', '');
        card.append(element('h4', source.outlet), element('p', source.report));
        return card;
    }));
    get('event-list').querySelector('[aria-current]')?.removeAttribute('aria-current');
    activeButton.setAttribute('aria-current', 'true');
    get('event').hidden = false;
    if (moveFocus) get('event-heading').focus();
}

async function loadSnapshot() {
    try {
        const response = await fetch('/snapshot.json', { cache: 'no-store', redirect: 'error' });
        if (!response.ok) throw new Error(`Snapshot request returned ${response.status}`);
        const { events, status } = await response.json();
        if (!Array.isArray(events) || !status || typeof status !== 'object') throw new Error('Unexpected snapshot format');
        const metrics = Object.entries({ 'Total revisions': status.totalRevisions,
            'Pending analysis': status.counts?.pending, 'Awaiting review': status.counts?.awaitingReview,
            'Simulated review complete': status.counts?.approved }).filter(([, value]) => typeof value === 'number');
        const reviews = new Map(status.currentRevisions.map(({ eventId, state }) => [eventId, state]));
        get('pipeline-metrics').replaceChildren(...metrics.flatMap(([key, value]) => [
            element('dt', key.replaceAll('_', ' ')), element('dd', value.toLocaleString()),
        ]));
        get('pipeline-details').hidden = !metrics.length;
        const items = events.map(event => {
            const item = element('li', '');
            const button = element('button', event.title);
            button.type = 'button';
            button.className = 'event-button';
            button.addEventListener('click', () => renderEvent(event, reviews.get(event.id), button, true));
            item.append(button);
            return item;
        });
        get('event-list').replaceChildren(...items);
        if (items.length) renderEvent(events[0], reviews.get(events[0].id), items[0].firstElementChild, false);
        get('collection-status').textContent = events.length
            ? `${events.length} report cards in this fixture snapshot. Matching headlines are not independent confirmation.`
            : 'No report cards are available in this fixture snapshot.';
        get('collection').hidden = !items.length;
    } catch (error) {
        console.error(error);
        get('collection-status').textContent = 'Could not load the local collection snapshot. Check the prototype terminal and reload.';
    }
}

loadSnapshot();
