(() => {
    'use strict';

    const byId = (id) => document.getElementById(id);
    const text = (id, value) => { byId(id).textContent = value; };
    const show = (id, visible) => { byId(id).hidden = !visible; };
    const say = (message) => text('pilot-status', message);
    const isText = (value) => typeof value === 'string' && value.trim() !== '';
    const isBusStory = (story) => story.id === 'bus-lane';
    const isStory = (story) => story &&
        ['id', 'title', 'place', 'question', 'summary', 'bridge', 'updateTitle', 'update', 'updateScope'].every((key) => isText(story[key])) &&
        Array.isArray(story.sources) && story.sources.length > 0 && story.sources.every((source) => source && isText(source.outlet) && isText(source.report)) &&
        Array.isArray(story.branches) && story.branches.length > 0 && story.branches.every(isText);

    const states = new Map();
    const blankDraft = (original = '') => ({ original, interpretation: '', scope: 'question', stance: '', qualification: '', statement: null });
    let stories = [];
    let activeStory;
    let viewingUpdate = false;
    let eventSequence = 0;

    function stateFor(story) {
        if (!states.has(story.id)) {
            states.set(story.id, {
                draft: blankDraft(), history: [], nextStatement: 1, samOpen: false, update: 0,
                bridge: { result: '', correction: '', editing: false }
            });
        }
        return states.get(story.id);
    }

    const current = () => stateFor(activeStory);

    function element(tag, value = '', className = '') {
        const node = document.createElement(tag);
        node.textContent = value;
        if (className) node.className = className;
        return node;
    }

    function directional(tag, value, className) {
        const node = element(tag, value, className);
        node.dir = 'auto';
        return node;
    }

    function renderFeed() {
        // The fixture has no date fields; its array order is the base timeline.
        const laterEvents = stories.filter((story) => states.get(story.id)?.update)
            .sort((left, right) => states.get(right.id).update - states.get(left.id).update);
        const events = [...laterEvents.map((story) => [story, true]), ...stories.map((story) => [story, false])];
        byId('event-list').replaceChildren(...events.map(([story, followUp]) => {
            const item = element('li');
            const button = element('button', '', 'event-button');
            button.type = 'button';
            button.dataset.storyId = story.id;
            button.dataset.event = followUp ? 'follow-up' : 'original';
            if (story === activeStory && followUp === viewingUpdate) button.setAttribute('aria-current', 'true');
            button.append(directional('span', followUp ? story.updateTitle : story.title),
                directional('span', followUp ? `Follow-up · ${story.place}` : story.place, 'event-place'));
            button.addEventListener('click', () => openStory(story, followUp, true));
            item.append(button);
            return item;
        }));
    }

    function openStory(story, followUp = false, focus = false) {
        activeStory = story;
        viewingUpdate = followUp;
        text('story-place', story.place);
        text('story-title', story.title);
        text('story-summary', story.summary);
        text('story-question', story.question);
        text('follow-up-title', story.updateTitle);
        text('follow-up-report', story.update);
        text('follow-up-scope', story.updateScope);
        byId('source-list').replaceChildren(...story.sources.map(({ outlet, report }) => {
            const item = element('li');
            item.append(directional('h4', outlet), directional('p', report));
            return item;
        }));
        byId('branch-list').replaceChildren(...story.branches.map((branch) => directional('li', branch)));
        byId('position-scope').replaceChildren(new Option('Main question', 'question'),
            ...story.branches.map((branch, index) => new Option(branch, `branch-${index}`)),
            new Option('Unmapped idea', 'unmapped'));
        show('sam-section', isBusStory(story));
        text('bridge-kind', isBusStory(story) ? 'Scope bridge' : 'Editorial bridge');
        text('bridge-intro', isBusStory(story)
            ? 'A curated invitation to check scope, not a verdict. Feedback is self-assessed; nothing is sent to Sam or treated as agreement or mutual recognition.'
            : 'A curated invitation to check scope or reasoning, not a verdict. Feedback is private and does not establish agreement.');
        text('bridge-prompt', story.bridge);
        renderFeed();
        renderDraft();
        renderHistory();
        renderSam();
        renderBridge();
        renderUpdate();
        if (focus) byId(followUp ? 'follow-up-title' : 'story-title').focus();
    }

    const draftFields = {
        original: 'original', interpretation: 'interpretation', 'position-scope': 'scope',
        stance: 'stance', qualification: 'qualification'
    };

    function renderQualification() {
        const { stance } = current().draft;
        const qualified = stance === 'conditional' || stance === 'partially_accept';
        show('qualification-field', qualified);
        byId('qualification').required = qualified;
        text('qualification-label', stance === 'conditional' ? 'What is your condition?' : 'Which part do you accept?');
    }

    function renderDraft() {
        const draft = current().draft;
        for (const [id, key] of Object.entries(draftFields)) byId(id).value = draft[key];
        byId('interpretation').setCustomValidity('');
        byId('qualification').setCustomValidity('');
        text('confirm-position', draft.statement === null ? 'Confirm private position' : 'Confirm private revision');
        renderQualification();
    }

    function activePositions() {
        const latest = new Map();
        for (const revision of current().history) latest.set(revision.statement, revision);
        return [...latest.values()].filter((revision) => !revision.withdrawn);
    }

    function appendRevision(revision) {
        const state = current();
        state.history.push({ ...revision, sequence: state.history.length + 1, afterUpdate: Boolean(state.update) });
        renderHistory();
        renderUpdate();
    }

    function renderHistory() {
        const { history } = current();
        const active = new Set(activePositions().map(({ sequence }) => sequence));
        show('history-empty', history.length === 0);
        byId('position-history').replaceChildren(...history.slice().reverse().map((revision) => {
            const latest = active.has(revision.sequence);
            const item = element('li', '', 'history-item');
            item.dataset.statement = revision.statement;
            const label = revision.withdrawn ? 'Withdrawn' : latest ? 'Current' : 'Earlier version';
            item.append(element('p', `Statement ${revision.statement} · ${label} · ${revision.afterUpdate ? 'After follow-up' : 'Before follow-up'}`, 'kicker'));
            if (!revision.withdrawn) {
                item.append(directional('p', `${revision.stanceLabel} · ${revision.scopeLabel}`),
                    directional('p', `Interpretation: ${revision.interpretation}`),
                    directional('p', `Original: ${revision.original || '(not provided)'}`));
                if (revision.qualification) item.append(directional('p', `Qualification: ${revision.qualification}`));
            }
            if (latest) {
                const controls = element('div', '', 'actions');
                const revise = element('button', 'Review / revise', 'secondary');
                revise.type = 'button';
                revise.dataset.action = 'revise-position';
                revise.addEventListener('click', () => {
                    const state = current();
                    const draft = state.draft;
                    const changes = (draft.original && draft.original !== revision.original) ||
                        draft.interpretation || draft.stance || draft.qualification || draft.scope !== 'question';
                    if (changes && !window.confirm('Load the confirmed version and replace the current draft?')) return;
                    state.draft = { ...revision };
                    renderDraft();
                    byId('interpretation').focus();
                    say('Confirmed version loaded for private review. Confirm to keep it or save a revision.');
                });
                const withdraw = element('button', 'Withdraw', 'quiet');
                withdraw.type = 'button';
                withdraw.dataset.action = 'withdraw-position';
                withdraw.addEventListener('click', () => {
                    if (!window.confirm('Withdraw this position? Earlier versions will remain in this tab’s private history.')) return;
                    if (current().draft.statement === revision.statement) {
                        current().draft.statement = null;
                        renderDraft();
                    }
                    appendRevision({ statement: revision.statement, withdrawn: true });
                    byId('reflection-heading').focus();
                    say('Position withdrawn. Earlier versions remain in this tab’s private history.');
                });
                controls.append(revise, withdraw);
                item.append(controls);
            }
            return item;
        }));
    }

    function renderSam() {
        const open = isBusStory(activeStory) && current().samOpen;
        show('sam-account', open);
        byId('show-sam').setAttribute('aria-expanded', String(open));
        text('show-sam', open ? 'Hide Sam’s shared account' : 'View Sam’s shared account');
    }

    function renderBridge() {
        const { bridge, update, samOpen } = current();
        text('bridge-context', isBusStory(activeStory)
            ? samOpen
                ? 'Sam is talking about peak-hour reliability. Late-shift access is a separate scope, not a contradictory position. Don’t infer either reader’s view where none was shared.'
                : 'Compare who, when, and what the reporting covers. A difference in scope is not a disagreement.'
            : 'Consider what the reporting covers and what still needs to be checked. The prompt does not infer your stance.');
        const labels = {
            accurate: 'Marked accurate by you. This does not record agreement.',
            corrected: 'Private correction recorded. Neither position was changed.',
            skipped: 'Skipped for this story. No position was recorded.'
        };
        const status = update ? 'Stale · The follow-up changes the context for this earlier bridge.' : labels[bridge.result] || '';
        text('bridge-status', status);
        show('bridge-status', Boolean(status));
        show('bridge-prompt', Boolean(update) || bridge.result !== 'skipped');
        show('bridge-context', Boolean(update) || bridge.result !== 'skipped');
        show('bridge-actions', !update && !bridge.result);
        show('bridge-form', !update && !bridge.result && bridge.editing);
        byId('bridge-correct').setAttribute('aria-expanded', String(!update && !bridge.result && bridge.editing));
        byId('bridge-correction').value = bridge.correction;
        byId('bridge-correction').setCustomValidity('');
        const feedback = bridge.result === 'corrected' ? `Earlier private correction: ${bridge.correction}`
            : update && bridge.result ? labels[bridge.result]
                : update && bridge.correction.trim() ? `Unsubmitted correction draft: ${bridge.correction}` : '';
        show('bridge-feedback', Boolean(feedback));
        text('bridge-feedback', feedback);
    }

    function renderUpdate() {
        const { update } = current();
        const pending = activePositions().filter((position) => !position.afterUpdate).length;
        const reviewed = activePositions().length > 0;
        show('reveal-update', !update);
        show('follow-up-event', Boolean(update));
        show('review-positions', Boolean(update) && reviewed);
        text('review-status', pending
            ? `Review invited: ${pending === 1 ? 'one current position predates' : `${pending} current positions predate`} this event. You can keep, revise, or leave ${pending === 1 ? 'it' : 'them'} as-is.`
            : reviewed ? 'No current position awaits review.' : 'No private position is confirmed. You can add one if you wish.');
    }

    function recordBridge(result) {
        const { bridge, update } = current();
        if (update || bridge.result) return;
        bridge.result = result;
        bridge.editing = false;
        if (result !== 'corrected') bridge.correction = '';
        renderBridge();
        byId('bridge-heading').focus();
        say(byId('bridge-status').textContent);
    }

    for (const [id, key] of Object.entries(draftFields)) {
        byId(id).addEventListener('input', (event) => {
            const input = event.currentTarget;
            if (key === 'interpretation' || key === 'qualification') input.setCustomValidity('');
            current().draft[key] = input.value;
            if (key === 'stance') {
                byId('qualification').setCustomValidity('');
                renderQualification();
            }
        });
    }

    byId('draft-interpretation').addEventListener('click', () => {
        const { draft } = current();
        if (!draft.original.trim()) {
            byId('original').focus();
            say('Write original wording before copying it.');
            return;
        }
        if (draft.interpretation && draft.interpretation !== draft.original &&
            !window.confirm('Replace the current interpretation draft with your original wording?')) return;
        draft.interpretation = draft.original;
        renderDraft();
        byId('interpretation').focus();
        say('Original copied as a draft only. Review it before confirming.');
    });

    byId('reject-interpretation').addEventListener('click', () => {
        const { draft } = current();
        draft.interpretation = '';
        renderDraft();
        byId('interpretation').focus();
        say('Interpretation draft discarded. Your original wording and history are unchanged.');
    });

    byId('new-position').addEventListener('click', () => {
        const state = current();
        if ((state.draft.interpretation || state.draft.stance || state.draft.qualification || state.draft.scope !== 'question') &&
            !window.confirm('Start a new statement and replace this draft? Your original wording and confirmed history will stay.')) return;
        state.draft = blankDraft(state.draft.original);
        renderDraft();
        byId('interpretation').focus();
        say('New statement. Your original wording is available to use again.');
    });

    byId('reflection-form').addEventListener('submit', (event) => {
        event.preventDefault();
        const state = current();
        const { draft } = state;
        for (const id of ['interpretation', 'qualification']) {
            const input = byId(id);
            if (input.required && !input.value.trim()) {
                input.setCustomValidity('Enter a response, not just spaces.');
                input.reportValidity();
                return;
            }
        }
        appendRevision({ ...draft, statement: draft.statement ?? state.nextStatement++,
            qualification: byId('qualification').required ? draft.qualification.trim() : '',
            stanceLabel: byId('stance').selectedOptions[0].textContent,
            scopeLabel: byId('position-scope').selectedOptions[0].textContent });
        state.draft = blankDraft(draft.original);
        renderDraft();
        say('Private position confirmed. Nothing was shared.');
    });

    byId('show-sam').addEventListener('click', () => {
        const state = current();
        state.samOpen = !state.samOpen;
        renderSam();
        renderBridge();
    });
    byId('bridge-accurate').addEventListener('click', () => recordBridge('accurate'));
    byId('bridge-skip').addEventListener('click', () => recordBridge('skipped'));
    byId('bridge-correct').addEventListener('click', () => {
        const { bridge } = current();
        bridge.editing = !bridge.editing;
        renderBridge();
        if (bridge.editing) byId('bridge-correction').focus();
    });
    byId('bridge-correction').addEventListener('input', (event) => {
        event.currentTarget.setCustomValidity('');
        current().bridge.correction = event.currentTarget.value;
    });
    byId('bridge-form').addEventListener('submit', (event) => {
        event.preventDefault();
        const { bridge } = current();
        if (!bridge.correction.trim()) {
            byId('bridge-correction').setCustomValidity('Enter a correction, not just spaces.');
            byId('bridge-correction').reportValidity();
            return;
        }
        recordBridge('corrected');
    });

    byId('reveal-update').addEventListener('click', () => {
        const state = current();
        if (state.update) return;
        state.update = ++eventSequence;
        viewingUpdate = true;
        renderFeed();
        renderBridge();
        renderUpdate();
        byId('follow-up-title').focus();
        say('Follow-up revealed. The earlier bridge is stale; your private work is unchanged.');
    });

    byId('clear-story').addEventListener('click', () => {
        if (!window.confirm('Clear this story’s drafts, private history, feedback, and simulated progress?')) return;
        states.delete(activeStory.id);
        openStory(activeStory, false, true);
        say('This story’s private work and simulated progress were cleared.');
    });
    byId('reset-pilot').addEventListener('click', () => {
        if (!window.confirm('Clear drafts, private history, feedback, and simulated progress for every story in this tab?')) return;
        states.clear();
        eventSequence = 0;
        openStory(stories[0], false, true);
        say('All private work and simulated progress were reset in this tab.');
    });

    async function loadStories() {
        try {
            const response = await fetch('./stories.json', { cache: 'no-store', credentials: 'omit', redirect: 'error' });
            if (!response.ok) throw new Error('Fixture unavailable');
            const data = await response.json();
            if (!Array.isArray(data) || !data.length || !data.every(isStory) || new Set(data.map(({ id }) => id)).size !== data.length) {
                throw new Error('Invalid fixture');
            }
            stories = data;
            openStory(stories[0]);
            show('pilot', true);
            show('reset-controls', true);
            text('load-status', '');
        } catch {
            text('load-status', 'Could not load the fictional events. Open this page from the local pilot server with stories.json beside it, then reload.');
        }
    }

    loadStories();
})();
