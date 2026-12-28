# Understanding Feed Pilot: Offline Phase 1 Protocol

**Status:** facilitator protocol for a fictional editorial prototype. This is a plan, not a report of sessions or findings.

## Purpose and boundaries

Use the ten fictional stories in `prototypes/UnderstandingFeedPilot/stories.json` to check whether people can understand an open question, distinguish reported statements from established facts, find a fair bridge, and correct an interpretation without being pushed toward agreement. Start with the bus-lane story as the acceptance fixture. The remaining stories vary region, subject, stakeholder, and unresolved scope.

This is an offline, facilitator-led prototype. Do not fetch or contact publishers, use real news items, call external APIs or models, collect participant positions into a profile, or publish test responses. The story outlets, places, events, reports, updates, and named test characters are wholly fictional. They are not evidence about real locations or people. Keep the existing social feed and all production systems out of scope.

The exercise tests editorial clarity and safe facilitation, not truth, consensus, political views, representativeness, product efficacy, or readiness for collection or paired exchange. Do not treat a story's multiple fictional reports as corroboration. Do not convert a participant's response into an endorsement or finding about the public.

## Local preview

From the repository root, run the local static prototype:

```powershell
node .\prototypes\UnderstandingFeedPilot\serve.cjs
```

Open [http://127.0.0.1:4173/](http://127.0.0.1:4173/). Stop the server with Ctrl+C when the preview is no longer needed. It serves only local prototype assets; do not expose it beyond the loopback interface.

## Readiness checklist

Before inviting anyone, the facilitator should:

- Use only the local static prototype and the fictional story set; verify airplane/offline mode or otherwise ensure no network requests are part of the session.
- Choose one or two stories, including the bus-lane story for the first walkthrough. Avoid rushing through all ten.
- Prepare a blank copy of the results template below. Do not preload example answers or fabricate sample results.
- Have a private, accessible setting, a visible stop/pause option, and a way to leave without explanation. Offer breaks and nonverbal responses.
- Decide whether notes are necessary. Default to no recording, no screenshots, no names, and no verbatim personal disclosures. If notes are useful, obtain separate opt-in consent and record only anonymized task observations.
- Do not run a session if privacy, accessibility, facilitator coverage, or the offline boundary cannot be maintained.

## Consent and participant choice

Read this before the exercise, in an accessible format:

> We are testing a fictional story prototype, not testing you. The places, reports, publishers, events, and updates are invented. You may skip any question, take a break, stop, or withdraw at any time without giving a reason. Please do not share personal or sensitive experiences; you may respond only to the fictional scenario. We will not publish your responses or use them to infer your beliefs. We will not record audio or video. If you choose to allow anonymized task notes, those notes will be used only to improve this prototype and will not identify you. Do you freely agree to take part, and separately, may I take anonymized task notes?

Obtain an affirmative answer to participation before starting. Ask separately about notes; “no” means no notes, not exclusion from the exercise. Do not record consent in a way that identifies the participant. If someone does not consent, thank them and do not begin. Reconfirm that they can change their mind at any point. If a participant starts sharing sensitive personal information, pause, remind them that disclosure is unnecessary, and let them choose whether to continue or stop; do not copy that disclosure into notes.

## Session protocol

Plan approximately 30–45 minutes, adapting or stopping sooner as needed. One facilitator can run the session; a second observer is optional and must follow the same note and privacy rules.

**Mandatory privacy check before every participant:** Close prior pilot tabs, open a fresh private browsing session and verify blank writing fields, no position history, no corrections and no revealed follow-ups. Do not proceed if prior activity is visible.

1. **Orient (3–5 minutes).** Explain the fictional/offline boundary, consent choices and right to skip or stop. Do not point out the editing controls before testing unaided correction. Do not ask for the participant's real-world position on any issue.
2. **Read (5 minutes).** Show a story and invite the participant to read its question, summary, sources, bridge and branches. Ask which details are reports and which are open questions. Leave the follow-up hidden until step 5: revealing it retires the original bridge controls.
3. **Explore (10–15 minutes).** Ask the participant to restate the central question in their own words, choose a branch to explore, and say what information they would need before drawing a conclusion. For the bus-lane fixture, check that peak-hour reliability and late-shift access remain distinct; Sam's explicitly shared perspective is limited to peak-hour reliability, and Mira's fixture note remains private. Do not imply either person speaks for a group.
4. **Correct (5–10 minutes).** Offer a fictional example verbally, such as Mira supporting faster buses but needing late service. Ask how the participant would correct an incomplete interpretation such as “Mira opposes bus lanes.” Let them try editing, qualifying, splitting or skipping without hints. Invite them to correct or skip the bridge before revealing the update. If they reveal it early, offer a different story and mark the original task unobserved. Distinguish unaided completion from assisted attempts. Never record their wording; note only task outcomes with permission.
5. **Revisit (3–5 minutes).** Show the update. Ask what changed, what remains unresolved, and whether the update justifies changing any interpretation. Explicitly check update scope—for the bus-lane fixture, weekdays changed; weekends did not. Never change a test character's or participant's position automatically.
6. **Close (3–5 minutes).** Ask whether any prompt felt leading, confusing, or pressuring; offer deletion of session notes if applicable; remind the participant how to withdraw notes; and thank them. Do not ask for a verdict on the issue or solicit a real personal story.

Use neutral prompts such as “What does this say?”, “What is still unknown?”, “How would you correct this wording?”, and “What would you want to check next?” Avoid “Which side is right?”, “Did this change your mind?”, or praise for agreement. Do not score the participant, compare participants, or disclose one participant's answers to another.

**Mandatory cleanup after every session, including early stops:** Select **Reset all pilot activity** and confirm. Verify blank fields, empty history, no saved corrections and no follow-ups. Close all pilot tabs and the private browsing session. If interrupted, close the private session immediately and verify a fresh blank session before another participant can see the device. Changing stories is not a reset.

## Stop gates

Stop the session immediately, without trying to complete the script, if any of the following occurs:

- The participant asks to stop, withdraws consent, appears distressed, or says the exercise feels coercive or unsafe.
- A participant begins disclosing sensitive personal information and does not want to continue after being reminded that disclosure is optional.
- A story appears to describe a real event or publisher, an attribution is mistaken for real reporting, or the prototype is mistaken for a real emergency or public-service notice.
- Private fixture material is exposed as public, a facilitator records identifying or sensitive content, or someone attempts to infer or label a participant's political, religious, health, or other sensitive beliefs.
- The offline boundary fails, a live service or external publisher is contacted, or the facilitator cannot protect the participant's privacy.

On a stop, close the prototype, do not probe for an explanation, and do not retain unnecessary notes. Follow the organization's established safeguarding or incident process where applicable; this protocol does not replace it. Document only the minimum operational fact needed to track the stop, without personal or sensitive details, and only when permitted.

### Gate before public rollout

This protocol governs participant sessions, not the restricted owner-operated demo. The [release plan](2026-12-25_understanding-feed-spec.md) defines separate checks for that demo. This protocol does not authorize live collection, public release, real personal-position storage, personalization, model/API use, or paired exchange. Before public rollout, the project owner must review completed participant sessions and explicitly document that:

- Participants could distinguish fictional reports, attributed statements, open questions, and updates without facilitator correction.
- The bus-lane scope distinction and weekday-only update were understood without treating Sam's view as broader than he shared or exposing Mira's private note.
- Participants could correct, qualify, or skip interpretations without pressure; unresolved issues stayed visibly unresolved.
- No stop condition, privacy breach, misleading real-world attribution, or unaddressed accessibility barrier occurred. Any incident is resolved through the relevant process before reconsideration.
- Proposed changes and remaining risks are recorded, and a separate authorization and readiness review exists for the proposed next phase.

If a criterion is not met, revise the prototype and repeat only with fresh consent. Passing this editorial check is not evidence that later technical, privacy, sourcing, moderation, or security gates have passed.

## Results template

Complete one blank record per session only if the participant separately consented to anonymized notes. Otherwise record no participant-level response. Use session codes that cannot identify a person. Leave unknown fields blank; do not infer or fill gaps. Summarize observations, not conclusions about people or populations. Do not enter findings until a session has actually occurred.

```text
Session code:
Date (optional, coarse only):
Story ID(s):
Facilitator:
Participation consent obtained: yes / no
Separate anonymized-notes consent obtained: yes / no
Session completed / stopped / withdrawn:
Stop gate or reason (minimum operational detail; no personal content):

Task observations (notes only if permitted):
- Correctly distinguished reports from established facts:
- Restated the central question:
- Identified unresolved scope or missing information:
- Fairness, leading language, or attribution corrections offered:
- Understood update and its scope:
- Skip, pause, correction, or accessibility issue observed:

Facilitator observations, separated from participant statements:
Unresolved risks or questions:
Prototype change proposed (not yet implemented):
Follow-up needed before another session:
Notes deletion/withdrawal request and completion, if applicable:

No aggregate result entered until the review method, eligible-session denominator,
missing/stopped/withdrawn sessions, and privacy-safe reporting rule are documented.
```

## Handling notes and reporting

Keep approved notes in the designated access-controlled research location, separate from account, profile, argument, or production data. Do not include names, contact details, political or other sensitive labels, or unnecessary verbatim text. State a retention and deletion date before collection; honor withdrawal requests to the extent notes can still be identified without collecting identity. Restrict access to the facilitator/research owner and delete notes on schedule. If these controls are unavailable, run the exercise without notes.

When results are eventually reported, state the number of sessions actually completed and the denominator for every count; distinguish participant statements from facilitator interpretation; disclose stopped, skipped, missing, and withdrawn sessions where safe; and avoid claims of representativeness or effectiveness. A blank template is not a result. No findings are asserted in this document.
