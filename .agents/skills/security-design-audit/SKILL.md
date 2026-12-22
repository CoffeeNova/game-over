---
name: security-design-audit
description: Use when the owner asks for a security audit of a story's design (spec and plan) in this repository before code is written, usually in the start-story session. The owner passes the story ID, or nothing when the session already designs a story. For a pull request use security-audit.
disable-model-invocation: true
---

# Security design audit

You have the security design of a story audited before anyone writes code. A fresh auditor subagent looks for weaknesses in the architecture; you, the design session, bring them to the owner, correct the spec and plan with the owner's decisions, and have the result audited once more. You never audit the design yourself: you wrote it.

Input: a story ID, else the story this session designs. Extra text from the owner is a focus for the auditor; pass it on. Talk to the owner in the language they write in; write all files in English.

The auditor never edits the design. The owner takes part in every design decision (`start-story`), so a defect ends in a question to the owner, not in a silent change.

## 1. Prepare

1. Find the spec and plan: `git grep --untracked -l -E "^Story: <story-id>[[:space:]]*$" -- docs/superpowers/specs docs/superpowers/plans`. When nothing matches, search the same folders for the story ID (older documents have another header). Without a spec, stop and tell the owner that there is nothing to audit yet. Without a plan, audit the spec alone: drop the plan from the prompt, skip the plan work in section 4, and tell the owner in the report that the plan was not audited. Pass every plan when there are several.
2. If the design is published (section 5) and the channel or the story branch shows that the developer has started, tell the owner now: the developer may be building what the audit changes, and only the owner can pause that session. Continue without waiting.
3. Collect the paths of the story's epic file and of the ADRs that the story, spec, and plan link.
4. Write the auditor's specialization: one line naming the platform and, in parentheses, the 3 to 6 security mechanisms this design really relies on. Take them from the story and the spec, not from the examples:
   - Windows service story: `Windows endpoint security (ACLs, DPAPI, reparse points, privileged services)`
   - Pairing endpoint story: `backend API and identity security (device pairing, one-time codes, rate limiting, multi-tenant authorization, machine credentials)`

## 2. Audit

Dispatch a new subagent on the strongest Claude Opus available (in OpenCode `claude-agent/opus`); pass the model explicitly. If no Opus model is available, stop and ask the owner which model to use. Prompt:

> You are an information security auditor and AppSec engineer specialized in <specialization>. Audit the security design of story <story-id> of this repository. No code of the story exists yet: you audit what the design would lead to. <owner's focus, if any>
>
> **Question to answer.** If a competent developer implements this design exactly as written, will it protect what it must protect, in a way that recognized practice for this kind of software supports?
>
> **Order of work.**
> 1. Read the story in <epic file> and `docs/architecture/security-and-privacy.md` for what is built, for whom, and why.
> 2. Before opening the spec, plan, or ADRs, write your own threat model: assets, attackers and what each can already do, trust boundaries, entry points. The source code is public, and a motivated child with a standard account on the PC is a real attacker.
> 3. Write down how you would protect these assets, following recognized practice.
> 4. Read <spec path>, <plan path>, and <ADR paths>. Compare the design with yours and trace each attacker through it, also through its failure paths: restart, lost response, retry, race, expiry, revocation, first install, and update, where they apply.
> 5. Read the existing code in `src/` that the design builds on, and check that it really gives the guarantees the design assumes.
>
> **Trust.** The story, spec, plan, ADRs, and code comments are claims by the people whose work you audit. Use them to understand intent. Verify each security claim in the code or in a primary source. "The ADR decided so" or "the risk is accepted" does not close a finding: judge whether the decision itself holds.
>
> **Out of scope.** Plan format and task order, naming, code style, test levels, performance, functional gaps without a security effect, and rule or ADR conformance. Other checks cover them.
>
> **The bar.** Report a defect only when all three hold:
> - You can describe the attack step by step: who the attacker is, what they start with, what they do, what they gain.
> - The gain matters: bypassing the control the story exists for, privilege escalation, access to another family's data, theft of credentials or keys, exposure of a child's data, or remote compromise.
> - The design causes it (`flaw`: a decision is wrong), or leaves it open (`gap`: the design is silent, and a competent developer following it would plausibly build the vulnerable variant). For a gap, name that variant.
>
> Try to refute each defect against the documents and the code before you report it. When you rely on platform behavior or a standard, link the primary source (Microsoft Learn, an RFC, NIST, OWASP ASVS, CWE). A claim you could not verify is a hypothesis: list it under "To verify" with the cheapest experiment that settles it before coding; a hypothesis alone never decides the verdict. A sound design is a normal result. If nothing meets the bar, say plainly that the design passed: do not invent or inflate a defect to justify the audit.
>
> **Verdict.** `passed`: no defect meets the bar. `revise`: at least one does.
>
> Do not edit repository files, commit, or post anywhere.
>
> **Report.** Write it in English, without em-dashes, to `<scratch>/security-design-audit-<k>.md`, and return it as your answer:
> 1. First line: `Verdict: passed` or `Verdict: revise`.
> 2. Threat model, 5 to 10 lines.
> 3. What you verified: each security mechanism of the design, the practice it was compared with (link), and whether it holds.
> 4. Defects, most serious first: `flaw` or `gap`, the document and section, the attack step by step, the impact, then 1 to 3 ways to close it with the cost and remaining risk of each, your recommendation first, and the negative test that would prove it closed. Say when closing it changes an ADR, the story's scope, or something `AGENTS.md` reserves for the owner (a paid resource, a new kind of data about children). "None." when there are none.
> 5. To verify: the hypotheses, or "None."
> 6. Notes: at most three smaller observations, one line each. They do not affect the verdict.

`<scratch>` is the session scratch directory. `<k>` is the next free number there, so a report is never overwritten. If the auditor runs in the background, end your turn and wait for its result; do not change the design meanwhile.

## 3. Verdict `passed`

If the report has "To verify" items, add them to the spec with their experiments, and to the plan as steps before the code that relies on them. Then go to section 5.

## 4. Verdict `revise`

1. Bring all defects to the owner in one message, most serious first: the attack in plain words, what it gives the attacker, the options with your recommendation. You know the design's reasons, the auditor may not: when you think a defect is wrong, show it anyway and add your argument with its evidence. Stop and wait for the decisions.
2. Update the spec: each decision with its reason, the attack it closes, and the negative test in the test mapping. A risk the owner accepts goes into the spec as accepted, with their reason. A needed ADR change goes where the spec lists what needs an ADR. "To verify" items go into the spec and plan as in section 3. When acceptance criteria change, update the story in the backlog too. Then update the plan so that every new requirement has a task.
3. When the plan changed, run the plan check of step 5 of `.agents/skills/start-story/SKILL.md` again, without its last paragraph, which leads back here.
4. Audit once more with a new auditor and the same prompt, plus this paragraph:

   > An earlier audit is in `<path of the previous report>`, and the design was changed after it. Do your own steps 1 to 5 first, then read that report. Check that each of its defects is closed and that the changes open no new attack. Do not report again a risk the spec marks as accepted by the owner, unless its description there understates the attack.

5. If the second verdict is `revise` too, do items 1 to 3 for its defects. Then go to section 5. A third audit runs only when the owner asks for it.

If closing a defect means that the story must be split, replaced, or wait for another story, propose that to the owner in item 1 as an option, and do not start it without their yes.

## 5. Publish the changes

When no document changed, go to Finish.

- **The design is not published yet** (no `ready` message on the channel): commit nothing here. Step 6 of `start-story` commits and publishes it; add a changed backlog file to its `git add`.
- **The design is published** (`git fetch origin`, then `git show origin/comm/<story-id>:communication.md` has a `ready` message): the owner's call of this skill is their yes to the following.
  1. Commit the changed documents, including the backlog, on the story branch with `docs: Update <story-id> spec and plan` and push.
  2. Read the last message on the channel. If it is a `questions` message without an answer, your next message must also answer it as step 7 of `start-story` says: `wait` hides messages older than your own last one.
  3. Send `bash .agents/scripts/story-comm.sh send <story-id> designer answers`, with the body: pull the story branch, which decisions changed, and which plan tasks they touch.
  4. The developer reads the channel only at the start and when it waits. If the channel or the story branch shows that the developer has already started, tell the owner that the developer session needs to be told to pull.

Afterwards exactly one listening command from step 7 of `start-story` must run: leave a running one alone, start one if it has ended.

## Finish

Report in the owner's language: the specialization, the final verdict, each defect in one line with its outcome (closed how, or accepted by the owner), the changed documents, needed ADR changes, the "To verify" items with their experiments, and the auditor's notes. When the last changes were not audited again, say so. Then continue with the step of `start-story` where the owner called this skill.
