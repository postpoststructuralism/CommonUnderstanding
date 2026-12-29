(() => {
    const component = document.querySelector('[data-briefing-questions]');
    if (!component) return;

    const form = component.querySelector('[data-bq-form]');
    if (!form) return;

    const branches = [...component.querySelectorAll('[data-bq-branch]')];
    const proposition = component.querySelector('[data-bq-proposition]');
    const question = component.querySelector('[data-bq-question]');
    const dependencies = component.querySelector('[data-bq-dependencies]');
    const position = component.querySelector('[data-bq-position]');
    const answer = component.querySelector('[data-bq-answer]');
    const next = component.querySelector('[data-bq-next]');
    const notes = [...component.querySelectorAll('[data-bq-note]')];
    const number = component.querySelector('[data-bq-number]');
    const confirm = component.querySelector('[data-bq-confirm]');
    const save = component.querySelector('[data-bq-save]');
    const status = component.querySelector('[data-bq-status]');
    const skip = component.querySelector('[data-bq-skip]');

    const branchKinds = {
        evidence: ['Evidence'],
        assumptions: ['Assumption'],
        implications: ['Claim', 'Conclusion']
    };
    const prompts = {
        evidence: text => `What evidence would strengthen or weaken “${text}”?`,
        assumptions: text => `What would have to be true for “${text}” to follow? Which premise is least settled?`,
        implications: text => `If “${text}” is accurate, what would follow—and what would not?`
    };
    let activeBranch = '';

    const clearReflection = () => {
        position.value = '';
        answer.value = '';
        next.hidden = true;
        next.textContent = '';
        notes.forEach(note => { note.value = ''; });
        number.value = '';
        confirm.disabled = true;
        save.disabled = true;
        dependencies.textContent = '';
    };

    const updateQuestion = () => {
        const option = proposition.selectedOptions[0];
        if (!activeBranch || !option || !option.value) {
            question.textContent = activeBranch
                ? `Choose a reviewed ${activeBranch === 'assumptions' ? 'assumption' : activeBranch === 'implications' ? 'claim or conclusion' : 'evidence'} proposition.`
                : 'Choose a focus to see a question grounded in a reviewed proposition.';
            dependencies.textContent = '';
            return;
        }

        const label = option.dataset.text;
        question.textContent = prompts[activeBranch](label);
        next.textContent = '';
        next.hidden = true;
        const linked = option.dataset.depends;
        dependencies.textContent = linked
            ? `Listed dependencies: propositions ${linked}. These links describe structure, not whether a claim is true.`
            : '';
    };

    const invalidateConfirmation = () => {
        save.disabled = true;
        confirm.disabled = !activeBranch || !proposition.value || !position.value;
        number.value = '';
        if (status.textContent) status.textContent = 'Edited. Confirm this reflection again before saving.';
    };

    const reset = () => {
        activeBranch = '';
        branches.forEach(button => button.setAttribute('aria-pressed', 'false'));
        [...proposition.options].forEach(option => {
            option.hidden = Boolean(option.value);
        });
        proposition.value = '';
        proposition.disabled = true;
        clearReflection();
        status.textContent = '';
        updateQuestion();
    };

    branches.forEach(button => button.addEventListener('click', () => {
        activeBranch = button.dataset.bqBranch;
        branches.forEach(item => item.setAttribute('aria-pressed', String(item === button)));
        const allowed = branchKinds[activeBranch] ?? [];
        const preferred = [...proposition.options].find(option => allowed.includes(option.dataset.kind));
        [...proposition.options].forEach(option => { option.hidden = false; });
        proposition.value = preferred?.value ?? proposition.options[1].value;
        proposition.disabled = ![...proposition.options].some(option => option.value && !option.hidden);
        clearReflection();
        status.textContent = proposition.disabled
            ? `No reviewed ${activeBranch === 'assumptions' ? 'assumption' : activeBranch === 'implications' ? 'claim or conclusion' : 'evidence'} proposition is available. Choose another focus or skip; no view is inferred.`
            : '';
        updateQuestion();
        if (!proposition.disabled) proposition.focus();
    }));

    proposition.addEventListener('change', () => {
        clearReflection();
        status.textContent = '';
        updateQuestion();
    });

    const updateFollowup = () => {
        invalidateConfirmation();
        updateQuestion();
        if (answer.value.trim()) {
            next.textContent = activeBranch === 'assumptions'
                ? 'What would change if this assumption did not hold?'
                : activeBranch === 'implications'
                    ? 'Who might be affected differently, and what evidence would show that?'
                    : 'What independent source or observation could strengthen or challenge your answer?';
            if (position.value === 'unknown') next.textContent = 'What information or source would help you decide?';
            else if (position.value && position.value !== 'not-applicable') next.textContent += ' What might change or qualify your view?';
            next.hidden = false;
        }
    };
    position.addEventListener('change', updateFollowup);
    answer.addEventListener('input', updateFollowup);
    notes.forEach(note => note.addEventListener('input', invalidateConfirmation));

    confirm.addEventListener('click', () => {
        if (!activeBranch || !proposition.value || !position.value) return;
        number.value = proposition.value;
        save.disabled = false;
        const selectedPosition = position.selectedOptions[0].textContent;
        const response = answer.value.trim();
        const condition = notes[0].value.trim();
        const bridge = notes[1].value.trim();
        status.textContent = `Your position: ${selectedPosition}. ${response ? `Your reflection: ${response}. ` : ''}${condition ? `Condition: ${condition}. ` : ''}${bridge ? `Common ground: ${bridge}. ` : ''}Edit anything that doesn't fit. Nothing is saved until you choose “Save confirmed position to my private map.”`;
    });

    skip.addEventListener('click', () => {
        reset();
        status.textContent = 'Skipped. This does not indicate a view.';
        branches[0]?.focus();
    });

    form.addEventListener('submit', event => {
        if (event.submitter !== save || save.disabled || !number.value || !position.value) event.preventDefault();
    });

    window.addEventListener('pagehide', reset);
    window.addEventListener('pageshow', reset);
    reset();
})();
