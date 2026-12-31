(() => {
    const section = document.querySelector('[data-work-interview]');
    if (!section) return;

    const items = [
        ['Current needs', 'I need predictable paid hours more than flexibility right now.', 'needs', 'Predictable paid hours are a priority right now.'],
        ['Current needs', 'I need some control over when I work each week.', 'needs', 'I need some control over my weekly schedule.'],
        ['Strengths', 'I can show an example of how I organized supplies, schedules, or records.', 'strengths', 'I can give an example of organizing supplies, schedules, or records.'],
        ['Strengths', 'I can show an example of helping someone learn a task or solve a problem.', 'strengths', 'I can give an example of helping someone learn a task or solve a problem.'],
        ['Work interests', 'I would enjoy testing, fixing, or making something practical.', 'goals', 'I would like to explore hands-on work such as testing, repair, or making things.'],
        ['Development', 'I would try an unfamiliar task if I could practice with someone first.', 'goals', 'I would like guided practice before taking on unfamiliar tasks.'],
        ['Community contribution', 'I would like to share decisions about how a team runs its work.', 'goals', 'I would like to explore shared decision-making at work.', 'I am not looking for shared decision-making right now.'],
        ['Community contribution', 'If my income needs were covered, I would consider exchanging a little time or skill with neighbours.', 'goals', 'If income needs are covered, I would consider a community time or skills exchange.', 'I am not looking for a time or skills exchange right now.']
    ];
    const find = name => section.querySelector(`[data-interview-${name}]`);
    const start = find('start');
    const card = find('card');
    const question = find('question');
    const review = find('review');
    const summary = find('summary');
    const apply = find('apply');
    const status = find('status');
    const answers = [];
    let index = 0;
    let touch = null;

    function showCard() {
        start.hidden = true;
        review.hidden = true;
        card.hidden = false;
        find('progress').textContent = `${index + 1} of ${items.length} · ${items[index][0]}`;
        question.textContent = items[index][1];
        find('back').disabled = index === 0;
        card.querySelectorAll('[data-interview-answer]').forEach(button => {
            button.setAttribute('aria-pressed', String(button.dataset.interviewAnswer === answers[index]));
        });
        status.textContent = '';
        question.focus();
    }

    function showReview() {
        card.hidden = true;
        review.hidden = false;
        summary.replaceChildren();
        items.forEach((item, i) => {
            const note = answers[i] === 'yes' ? item[3] : answers[i] === 'no' ? item[4] : undefined;
            if (!note) return;
            const label = document.createElement('label');
            label.className = 'd-block mb-1';
            const checkbox = document.createElement('input');
            checkbox.type = 'checkbox';
            checkbox.checked = true;
            checkbox.dataset.field = item[2];
            checkbox.value = note;
            label.append(checkbox, ` ${note}`);
            summary.append(label);
        });
        apply.disabled = !summary.childElementCount;
        status.textContent = apply.disabled ? 'No notes to add. You can still fill out the profile below.' : '';
        find('review-title').focus();
    }

    function answer(choice) {
        if (card.hidden) return;
        answers[index] = choice;
        if (index === items.length - 1) showReview();
        else { index++; showCard(); }
    }

    start.addEventListener('click', showCard);
    find('edit').addEventListener('click', () => { index = 0; showCard(); });
    find('back').addEventListener('click', () => { if (index > 0) { index--; showCard(); } });
    card.querySelectorAll('[data-interview-answer]').forEach(button => {
        button.addEventListener('click', () => answer(button.dataset.interviewAnswer));
    });
    question.style.touchAction = 'pan-y';
    question.addEventListener('pointerdown', event => {
        if (event.pointerType === 'touch' && event.isPrimary) {
            touch = { x: event.clientX, y: event.clientY };
        }
    });
    question.addEventListener('pointercancel', () => { touch = null; });
    question.addEventListener('pointerup', event => {
        if (!touch || event.pointerType !== 'touch' || !event.isPrimary) return;
        const dx = event.clientX - touch.x;
        const dy = event.clientY - touch.y;
        touch = null;
        if (Math.abs(dx) >= 55 && Math.abs(dx) > Math.abs(dy) * 1.5) answer(dx > 0 ? 'yes' : 'no');
    });

    apply.addEventListener('click', () => {
        const changes = new Map();
        summary.querySelectorAll('input:checked').forEach(input => {
            const field = document.getElementById(`profile-${input.dataset.field}`);
            const value = changes.get(field) ?? field.value.trim();
            if (!value.split('\n').includes(input.value)) {
                changes.set(field, [value, input.value].filter(Boolean).join('\n'));
            }
        });
        if ([...changes].some(([field, value]) => value.length > field.maxLength)) {
            status.textContent = 'The selected notes would exceed a profile field limit. Uncheck some notes or shorten your profile below, then try again.';
            return;
        }
        if (!changes.size) {
            status.textContent = 'No new notes selected.';
            return;
        }
        changes.forEach((value, field) => { field.value = value; });
        document.getElementById('transition-consent').checked = false;
        status.textContent = 'Notes added. Review your profile before sharing it.';
    });

    section.hidden = false;
})();
