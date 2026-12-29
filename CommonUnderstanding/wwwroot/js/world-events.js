(() => {
    const edition = document.querySelector('[data-world-events-edition]');
    if (edition) {
        window.addEventListener('pageshow', event => {
            if (event.persisted) window.location.reload();
        });
    }
    const reflection = document.querySelector('[data-reflection]');
    if (reflection) {
        const choice = reflection.querySelector('[data-reflection-choice]');
        const comparison = reflection.querySelector('[data-reflection-comparison]');
        const quote = reflection.querySelector('[data-reflection-proposition]');
        const position = reflection.querySelector('[data-reflection-position]');
        const notes = reflection.querySelectorAll('[data-reflection-note]');
        const confirm = reflection.querySelector('[data-reflection-confirm]');
        const status = reflection.querySelector('[data-reflection-status]');

        const save = reflection.querySelector('[data-map-save]');
        const number = reflection.querySelector('[data-map-number]');
        reflection.querySelector('[data-map-form]').addEventListener('submit', event => {
            if (event.submitter !== save || save.disabled) event.preventDefault();
        });
        const showSelection = () => {
            save.disabled = true;
            number.value = '';
            const proposition = document.getElementById(choice.value);
            quote.textContent = proposition?.textContent ?? '';
            comparison.hidden = !proposition;
            position.value = '';
            for (const note of notes) note.value = '';
            confirm.disabled = true;
            status.textContent = '';
        };

        const reset = () => {
            choice.value = '';
            showSelection();
        };

        const markUnconfirmed = () => {
            save.disabled = true;
            confirm.disabled = !position.value;
            if (status.textContent) status.textContent = 'Edited. Confirm again when ready.';
        };

        choice.addEventListener('change', showSelection);
        position.addEventListener('change', markUnconfirmed);
        for (const note of notes) note.addEventListener('input', markUnconfirmed);
        confirm.addEventListener('click', () => {
            if (!comparison.hidden && position.value) {
                number.value = String(choice.selectedIndex);
                save.disabled = false;
                const label = position.selectedOptions[0].textContent;
                const invitation = {
                    agree: 'Which part could someone with a different conclusion also accept?',
                    qualified: 'Would the claim still hold if your condition changed? Compare the populations and time periods involved.',
                    disagree: 'Is the difference about the evidence, a premise, or what follows from it? Identify a point you could check together.',
                    unknown: 'What source or observation would help you decide? Uncertainty is not disagreement.',
                    'not-applicable': 'Which group or circumstance would make the question relevant?'
                };
                status.textContent = `Confirmed for this proposition only: ${label}. ${invitation[position.value]} You can still edit or reset.`;
            }
        });
        reflection.querySelector('[data-reflection-reset]').addEventListener('click', () => {
            reset();
            choice.focus();
            status.textContent = 'Reflection cleared.';
        });
        window.addEventListener('pagehide', reset);
        window.addEventListener('pageshow', reset);
        reset();
        reflection.hidden = false;
    }
})();
