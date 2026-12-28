/**
 * Conversation Shell — client-side behaviour.
 *
 * Handles:
 *  - Loading conversation history from /api/conversation/history on page load
 *  - Message sending via fetch to /api/conversation/send
 *  - Journal panel toggle and loading from /api/conversation/journal
 *  - Auto-resizing textarea
 */

(function () {
    'use strict';

    const form = document.getElementById('conversationForm');
    const input = document.getElementById('messageInput');
    const thread = document.getElementById('conversationThread');
    const submittedPanel = document.getElementById('submittedMessagesPanel');
    const submittedList = document.getElementById('submittedMessageList');
    const submittedCount = document.getElementById('submittedMessageCount');
    const submittedEmpty = document.getElementById('submittedMessagesEmpty');
    const sendBtn = form?.querySelector('.cu-send-btn');
    const journalToggleBtn = document.getElementById('journalToggleBtn');
    const journalCloseBtn = document.getElementById('journalCloseBtn');
    const journalPanel = document.getElementById('journalPanel');
    const journalEntries = document.getElementById('journalEntries');

    const tokenUsageBtn = document.getElementById('tokenUsageBtn');
    const tokenUsageDialog = document.getElementById('tokenUsageDialog');
    const tokenUsageStatus = document.getElementById('tokenUsageStatus');
    let usageRequest = 0;

    async function refreshTokenUsage() {
        if (!tokenUsageDialog) return;
        const request = ++usageRequest;
        tokenUsageStatus.textContent = 'Loading…';
        const fields = ['lastRequestTokens', 'sessionTokens', 'lifetimeTokens'];
        fields.forEach(id => { document.getElementById(id).textContent = '—'; });
        try {
            const response = await fetch('/api/conversation/token-usage', { cache: 'no-store' });
            if (!response.ok) throw new Error('Unable to load token usage');
            const usage = await response.json();
            if (request !== usageRequest) return;
            const values = [usage.latestRequest?.totalTokens, usage.sessionTokens, usage.lifetimeTokens];
            fields.forEach((id, index) => {
                document.getElementById(id).textContent = values[index] == null
                    ? 'Not available' : values[index].toLocaleString();
            });
            tokenUsageStatus.textContent = '';
        } catch (error) {
            if (request !== usageRequest) return;
            tokenUsageStatus.textContent = 'Unable to load token usage. Close and reopen to retry.';
        }
    }

    if (tokenUsageBtn && tokenUsageDialog) {
        tokenUsageBtn.addEventListener('click', function () {
            if (!tokenUsageDialog.open) tokenUsageDialog.showModal();
            refreshTokenUsage();
        });
        document.getElementById('tokenUsageCloseBtn').addEventListener('click', function () {
            tokenUsageDialog.close();
        });
        tokenUsageDialog.addEventListener('close', function () { tokenUsageBtn.focus(); });
    }

    if (!form || !input || !thread) return;

    let isSending = false;
    let sessionId = null;
    let submittedMessageNumber = 0;
    let highlightedMessageTimer = null;

    thread.addEventListener('scroll', function () {
        thread.classList.toggle('cu-thread--browsing', !isAtLatest());
    }, { passive: true });

    submittedPanel?.addEventListener('toggle', function () {
        if (submittedPanel.open) scrollToLatest(false);
    });

    // ── Load conversation history on page load ────────────────────────
    loadHistory();

    // ── Journal panel toggle ──────────────────────────────────────────
    if (journalToggleBtn && journalPanel) {
        journalToggleBtn.addEventListener('click', function () {
            const isOpen = !journalPanel.hidden;
            if (isOpen) {
                journalPanel.hidden = true;
            } else {
                journalPanel.hidden = false;
                loadJournal();
            }
        });
    }

    if (journalCloseBtn && journalPanel) {
        journalCloseBtn.addEventListener('click', function () {
            journalPanel.hidden = true;
        });
    }

    // ── Auto-resize textarea ──────────────────────────────────────────
    input.addEventListener('input', function () {
        this.style.height = 'auto';
        this.style.height = Math.min(this.scrollHeight, 150) + 'px';
    });

    // ── Submit handler ────────────────────────────────────────────────
    form.addEventListener('submit', async function (e) {
        e.preventDefault();

        const message = input.value.trim();
        if (!message || isSending) return;

        isSending = true;
        sendBtn.disabled = true;

        const userMessage = appendMessage('user', message);
        input.value = '';
        input.style.height = 'auto';

        // Show typing indicator
        const typingId = showTyping();

        try {
            const body = { message: message };
            if (sessionId) body.sessionId = sessionId;

            const resp = await fetch('/api/conversation/send', {
                method: 'POST',
                headers: {
                    'Content-Type': 'application/json',
                    'RequestVerificationToken': getAntiForgeryToken()
                },
                body: JSON.stringify(body)
            });

            removeTyping(typingId);

            if (!resp.ok) {
                appendMessage('agent', 'I had trouble processing that. Could you try again?');
                return;
            }

            const data = await resp.json();
            if (data.sessionId) sessionId = data.sessionId;
            addSubmittedMessage(message, userMessage);
            appendMessage('agent', data.response);
            if (tokenUsageDialog?.open) refreshTokenUsage();

        } catch (err) {
            removeTyping(typingId);
            appendMessage('agent', 'Something went wrong on my end. Please try again.');
            console.error('Conversation error:', err);
        } finally {
            isSending = false;
            sendBtn.disabled = false;
            input.focus();
        }
    });

    // ── Enter to send (Shift+Enter for newline) ───────────────────────
    input.addEventListener('keydown', function (e) {
        if (e.key === 'Enter' && !e.shiftKey) {
            e.preventDefault();
            form.dispatchEvent(new Event('submit', { cancelable: true }));
        }
    });

    // ── History loading ───────────────────────────────────────────────

    async function loadHistory() {
        try {
            const resp = await fetch('/api/conversation/history');
            if (!resp.ok) return;

            const records = await resp.json();
            if (!records || records.length === 0) return;

            // Remove the greeting card since we have history
            const greetingCard = thread.querySelector('.cu-agent-card');
            if (greetingCard) greetingCard.remove();

            // Capture sessionId from first record
            if (records[0].sessionId) sessionId = records[0].sessionId;

            // Render all historical turns
            for (const record of records) {
                const userMessage = appendMessage('user', record.userMessage, new Date(record.timestamp));
                addSubmittedMessage(record.userMessage, userMessage);
                appendMessage('agent', record.agentResponse, new Date(record.timestamp));
            }
            scrollToLatest(false);
        } catch (err) {
            console.error('Failed to load conversation history:', err);
        }
    }

    // ── Journal loading ───────────────────────────────────────────────

    async function loadJournal() {
        if (!journalEntries) return;
        journalEntries.innerHTML = '<div class="cu-loading">Loading reflections&hellip;</div>';

        try {
            const resp = await fetch('/api/conversation/journal');
            if (!resp.ok) {
                journalEntries.innerHTML = '<div class="cu-error">Could not load journal entries.</div>';
                return;
            }

            const entries = await resp.json();
            if (!entries || entries.length === 0) {
                journalEntries.innerHTML =
                    '<div class="cu-journal-empty">' +
                        '<i class="bi bi-journal-plus"></i>' +
                        '<p>No reflections yet. Keep talking — the agent writes in its journal every few turns.</p>' +
                    '</div>';
                return;
            }

            journalEntries.innerHTML = '';
            for (const entry of entries) {
                journalEntries.appendChild(renderJournalEntry(entry));
            }
        } catch (err) {
            console.error('Failed to load journal:', err);
            journalEntries.innerHTML = '<div class="cu-error">Something went wrong loading the journal.</div>';
        }
    }

    function renderJournalEntry(entry) {
        const el = document.createElement('div');
        el.className = 'cu-journal-entry';

        const kindIcon = getKindIcon(entry.kind);
        const kindLabel = getKindLabel(entry.kind);
        const date = new Date(entry.createdAt);

        el.innerHTML =
            '<div class="cu-journal-entry-header">' +
                '<span class="cu-journal-entry-kind">' + kindIcon + ' ' + escapeHtml(kindLabel) + '</span>' +
                '<span class="cu-journal-entry-date">' + formatDate(date) + '</span>' +
            '</div>' +
            '<h3 class="cu-journal-entry-title">' + escapeHtml(entry.title) + '</h3>' +
            '<div class="cu-journal-entry-content">' + escapeHtml(entry.content) + '</div>';

        return el;
    }

    function getKindIcon(kind) {
        const icons = {
            'Reflection': '<i class="bi bi-chat-square-text"></i>',
            'PersonInsight': '<i class="bi bi-person-heart"></i>',
            'WorldInsight': '<i class="bi bi-globe2"></i>',
            'SelfReflection': '<i class="bi bi-robot"></i>',
            'Milestone': '<i class="bi bi-star"></i>',
            'Hope': '<i class="bi bi-sun"></i>'
        };
        return icons[kind] || '<i class="bi bi-journal-text"></i>';
    }

    function getKindLabel(kind) {
        const labels = {
            'Reflection': 'Reflection',
            'PersonInsight': 'Person Insight',
            'WorldInsight': 'World Insight',
            'SelfReflection': 'Self Reflection',
            'Milestone': 'Milestone',
            'Hope': 'Hope'
        };
        return labels[kind] || kind;
    }

    // ── Helpers ───────────────────────────────────────────────────────

    function appendMessage(role, text, timestamp) {
        const isUser = role === 'user';
        const time = timestamp || new Date();
        const shouldFollow = isAtLatest();
        const el = document.createElement('div');
        el.className = 'cu-message cu-message--' + role;
        el.innerHTML =
            '<div class="cu-message-avatar">' +
                (isUser ? '<i class="bi bi-person-fill"></i>' : '<i class="bi bi-robot"></i>') +
            '</div>' +
            '<div>' +
                '<div class="cu-message-bubble"></div>' +
                '<div class="cu-message-time">' + formatTime(time) + '</div>' +
            '</div>';
        const bubble = el.querySelector('.cu-message-bubble');
        const sourceBreak = isUser ? -1 : text.lastIndexOf('\n\nWikipedia first pass: ');
        if (sourceBreak === -1) {
            bubble.textContent = text;
        } else {
            bubble.textContent = text.slice(0, sourceBreak);
            const urls = /https:\/\/en\.wikipedia\.org\/w\/index\.php\?oldid=\d+(?:#[\w.%~-]+)?/g;
            const sources = text.slice(sourceBreak);
            let previous = 0;
            for (const match of sources.matchAll(urls)) {
                bubble.append(document.createTextNode(sources.slice(previous, match.index)));
                const link = document.createElement('a');
                link.href = match[0];
                link.textContent = match[0].includes('#') ? 'Reference' : 'Wikipedia revision';
                bubble.append(link);
                previous = match.index + match[0].length;
            }
            bubble.append(document.createTextNode(sources.slice(previous)));
        }
        if (isUser) {
            submittedMessageNumber += 1;
            el.id = 'conversation-message-' + submittedMessageNumber;
        }
        thread.appendChild(el);
        if (shouldFollow || isUser || isSending) scrollToLatest(isUser);
        return el;
    }

    function addSubmittedMessage(text, messageElement) {
        if (!submittedList || !submittedCount) return;

        const item = document.createElement('li');
        const button = document.createElement('button');
        button.type = 'button';
        button.className = 'cu-submitted-message';
        button.textContent = text;
        button.setAttribute('aria-label', 'Go to submitted message: ' + text);
        button.addEventListener('click', function () {
            const reduceMotion = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
            messageElement.scrollIntoView({ behavior: reduceMotion ? 'auto' : 'smooth', block: 'center' });
            thread.classList.add('cu-thread--browsing');
            messageElement.classList.remove('cu-message--highlighted');
            void messageElement.offsetWidth;
            messageElement.classList.add('cu-message--highlighted');
            window.clearTimeout(highlightedMessageTimer);
            highlightedMessageTimer = window.setTimeout(function () {
                messageElement.classList.remove('cu-message--highlighted');
            }, 1100);
        });
        item.appendChild(button);
        submittedList.appendChild(item);
        if (submittedCount) submittedCount.textContent = String(submittedList.children.length);
        if (submittedEmpty) submittedEmpty.hidden = true;
    }

    function isAtLatest() {
        return thread.scrollHeight - thread.scrollTop - thread.clientHeight < 48;
    }

    function scrollToLatest(animate) {
        const reduceMotion = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
        thread.scrollTo({
            top: thread.scrollHeight,
            behavior: animate && !reduceMotion ? 'smooth' : 'auto'
        });
        thread.classList.remove('cu-thread--browsing');
        if (!animate) return;

        thread.classList.remove('cu-thread--rolling');
        void thread.offsetWidth;
        thread.classList.add('cu-thread--rolling');
        window.setTimeout(function () {
            thread.classList.remove('cu-thread--rolling');
        }, reduceMotion ? 1 : 480);
    }

    function showTyping() {
        const shouldFollow = isAtLatest();
        const id = 'typing-' + Date.now();
        const el = document.createElement('div');
        el.id = id;
        el.className = 'cu-message cu-message--agent';
        el.innerHTML =
            '<div class="cu-message-avatar"><i class="bi bi-robot"></i></div>' +
            '<div class="cu-message-bubble">' +
                '<div class="cu-typing-indicator"><span></span><span></span><span></span></div>' +
            '</div>';
        thread.appendChild(el);
        if (shouldFollow || isSending) scrollToLatest(false);
        return id;
    }

    function removeTyping(id) {
        const el = document.getElementById(id);
        if (el) el.remove();
    }

    function escapeHtml(text) {
        const div = document.createElement('div');
        div.textContent = text;
        return div.innerHTML;
    }

    function formatTime(date) {
        return date.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });
    }

    function formatDate(date) {
        return date.toLocaleDateString([], { month: 'short', day: 'numeric', year: 'numeric' });
    }

    function getAntiForgeryToken() {
        const meta = document.querySelector('input[name="__RequestVerificationToken"]');
        return meta ? meta.value : '';
    }
})();