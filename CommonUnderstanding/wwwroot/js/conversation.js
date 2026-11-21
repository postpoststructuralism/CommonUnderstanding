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
    const sendBtn = form?.querySelector('.cu-send-btn');
    const journalToggleBtn = document.getElementById('journalToggleBtn');
    const journalCloseBtn = document.getElementById('journalCloseBtn');
    const journalPanel = document.getElementById('journalPanel');
    const journalEntries = document.getElementById('journalEntries');

    if (!form || !input || !thread) return;

    let isSending = false;
    let sessionId = null;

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

        // Render user message immediately
        appendMessage('user', message);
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
            appendMessage('agent', data.response);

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
                appendMessage('user', record.userMessage, new Date(record.timestamp));
                appendMessage('agent', record.agentResponse, new Date(record.timestamp));
            }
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
        const el = document.createElement('div');
        el.className = 'cu-message cu-message--' + role;
        el.innerHTML =
            '<div class="cu-message-avatar">' +
                (isUser ? '<i class="bi bi-person-fill"></i>' : '<i class="bi bi-robot"></i>') +
            '</div>' +
            '<div>' +
                '<div class="cu-message-bubble">' + escapeHtml(text) + '</div>' +
                '<div class="cu-message-time">' + formatTime(time) + '</div>' +
            '</div>';
        thread.appendChild(el);
        thread.scrollTop = thread.scrollHeight;
    }

    function showTyping() {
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
        thread.scrollTop = thread.scrollHeight;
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