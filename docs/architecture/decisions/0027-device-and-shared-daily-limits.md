# ADR-0027: Device and shared daily limits

Status: Accepted

## Context

The first domain model gave each child one daily limit per weekday and a per-child limit mode: `SharedAcrossDevices` (the limit covers the sum of the child's time on all PCs, the default) or `PerDevice` (the same limit applies on each PC separately). The mode is either/or: a parent cannot say "at most 2 hours on the gaming PC, at most 3 hours in total". Extra time grants had no target, so a grant could not say which PC it was meant for, and a PIN grant entered on one PC had no defined effect on the others.

## Decision

- A child has two kinds of daily limits:
  - a **device limit** for each PC mapped to the child: its own daily limit per weekday;
  - a **shared limit**: one daily limit per weekday on the sum of the child's time across all PCs.
- Each limit is 0 to 1440 minutes per weekday or unlimited. Both default to unlimited (a new child, a newly mapped PC).
- On a PC the child gets the smaller of the two remainders: `min(device limit - time on this PC, shared limit - time on all PCs)`, never below 0. When both are unlimited, time is unlimited.
- The weekday is the weekday of the family-local date; a limit does not depend on the day's length (23- and 25-hour DST days get the same limit).
- Grants have a target: one PC or all PCs. A PIN grant is entered on a PC and always targets that PC.
  - A grant of X minutes for all PCs adds X to the shared limit and X to every device limit.
  - A grant of X minutes for one PC adds X to that PC's device limit and X to the shared limit, so that PC gets exactly X more minutes no matter where the child spent time before (variant A). Side effect, accepted: the raised shared limit can also let other PCs use up to X of it, if their device limits allow; the X minutes can only be spent once.
  - Grants are summed: two grants of 1 hour for two different PCs raise the shared limit by 2 hours.
  - A grant never changes an unlimited limit.
- Each PC checks the shared limit against its own usage plus the per-device daily totals of the child's other PCs, which the server sends in the sync payload (M2, E05-F04). Until then the shared limit counts only the current PC.
- The rule is implemented once, in the shared policy engine `GameOver.Shared.Policy`, which the server and the Windows service both run.

## Alternatives

- Per-child limit mode `SharedAcrossDevices` or `PerDevice` (the previous model): simpler to explain, but a parent cannot combine a per-PC cap with a total cap.
- Variant B for a grant to one PC: raise the shared limit only as far as the device limit allows. Rejected: the child can get less than the parent granted, which is hard to explain.
- Grants only on the shared limit: a grant to a PC whose device limit is used up would have no effect.

## Consequences

- No limit mode. The stored policy holds a device limit per PC of the child and a shared limit (E05-F02-S01).
- A device limit ends when a parent unlinks the PC from the child (unmaps its accounts or maps them to another child), and a PC linked again starts unlimited, like a new one. The reset is a new policy version. An account that only disappears from the PC's report keeps the limit, because one incomplete report must not lift it. One exception is accepted: if the reset fails and the parent links the PC again before the retry, the old limit stays until the parent changes it.
- Status for the panel is per PC of the child (E05-F02-S02).
- Grants store their target PC or "all PCs".
- Shared limit usage across PCs stays eventually consistent, as before ([ADR-0010](0010-offline-first-sync.md)): small overruns caused by sync delay are accepted.
