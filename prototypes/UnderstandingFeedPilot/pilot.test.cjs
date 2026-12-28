const test = require('node:test');
const assert = require('node:assert/strict');
const { once } = require('node:events');
const { createPilotServer } = require('./serve.cjs');

async function startPilot(t) {
  const server = createPilotServer().listen(0, '127.0.0.1');
  t.after(() => server.close());
  await once(server, 'listening');
  return `http://127.0.0.1:${server.address().port}`;
}

test('participants can compare distinct sources and revisit each question after an update', async t => {
  const base = await startPilot(t);
  const response = await fetch(`${base}/stories.json`);
  const stories = await response.json();
  assert.equal(stories.length, 10);
  assert.equal(new Set(stories.map(s => s.id)).size, stories.length);
  for (const story of stories) {
    for (const key of ['id', 'title', 'place', 'summary', 'question', 'bridge', 'updateTitle', 'update', 'updateScope']) {
      assert.ok(story[key]?.trim(), `${story.id}: missing ${key}`);
    }
    assert.notEqual(story.title, story.updateTitle);
    assert.ok(new Set(story.branches).size >= 2, story.id);
    assert.ok(new Set(story.sources.map(s => s.outlet)).size >= 2, story.id);
    assert.ok(story.sources.every(s => s.report.trim()), story.id);
  }
  const bus = stories.find(s => s.id === 'bus-lane');
  assert.equal(bus.sources.length, 3);
  assert.match(`${bus.update} ${bus.updateScope}`, /weekday/i);
  assert.match(`${bus.update} ${bus.updateScope}`, /weekend/i);
});

test('pilot serves the local UI but neither exposes other files nor accepts submissions', async t => {
  const base = await startPilot(t);
  for (const route of ['/', '/pilot.js', '/pilot.css']) {
    const asset = await fetch(base + route);
    assert.equal(asset.status, 200, route);
    assert.ok((await asset.text()).trim());
  }
  assert.equal((await fetch(`${base}/serve.cjs`)).status, 404);
  assert.equal((await fetch(`${base}/stories.json`, { method: 'POST', body: 'private reflection' })).status, 404);
});
