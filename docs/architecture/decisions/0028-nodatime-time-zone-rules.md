# ADR-0028: NodaTime for time zone rules in the policy engine

Status: Accepted

## Context

The policy engine `GameOver.Shared.Policy` decides which family day an instant belongs to, which weekday's limit applies, and when the next day starts. It runs on the server (Linux containers) and in the Windows service, and both must give the same answer for the same inputs: the parent sees what the PC enforces ([ADR-0017](0017-independent-web-panel.md)).

With `TimeZoneInfo`, the server uses the Linux tzdata of its container image, and the PC uses Windows time zone data, onto which .NET maps IANA IDs ([.NET ICU time zone conversion](https://learn.microsoft.com/en-us/dotnet/core/extensions/globalization-icu#time-zone-conversion)). Whether the two actually differ for the family zones was not measured; a possible difference is the risk this decision avoids. `TimeZoneInfo` also leaves the start of a day where local midnight does not exist to hand-written code.

## Decision

- `GameOver.Shared.Policy` resolves IANA time zone IDs and day starts with [NodaTime](https://www.nuget.org/packages/NodaTime) (Apache-2.0) and its embedded TZDB (`DateTimeZoneProviders.Tzdb`). The start of a day is NodaTime's `AtStartOfDay`, the first valid instant of the date.
- NodaTime is internal to the engine: the public API uses only BCL types (`DateTimeOffset`, `DateOnly`, `DayOfWeek`, `string` time zone ID).
- An ID unknown to the embedded TZDB, including Windows zone IDs, is an expected error returned by the engine.
- Server and PC use the same NodaTime version, pinned in `src/Directory.Packages.props`.

## Alternatives

- `TimeZoneInfo`: no dependency, but platform time zone data that can differ between server and PC, and hand-written handling of skipped midnights.

## Consequences

- TZDB updates arrive only with a NodaTime package update.
- A PC client one release behind the server can use an older TZDB. Accepted as eventual consistency, like usage across PCs.
- NodaTime's behavior under trimming and Native AOT is unknown here; it is checked in the Windows client publishing spike (overview section 13).
- Families should validate the family time zone with the same source, so every accepted zone is known to the engine (note on E03-F01-S01).
