# Daily limits (server)

Endpoints: `GET` and `PUT /api/v1/children/{childId}/policy`. Source: [E05-F02-S01](../../../../backlog/epics/E05-policies.md). Format: [catalog README](../README.md).

### SRV-POL-01 A parent reads and saves the limits of a child

Status: Automated: SRV_POL_01_GetPolicy_ReturnsUnlimited_WhenNothingIsStored, SRV_POL_01_PutPolicy_StoresLimits_WhenTagIsCurrent
Source: E05-F02-S01

Preconditions:
- A parent has a family with one child and no PC.

Steps:
- When the parent sends `GET /api/v1/children/{childId}/policy`
- Then the response is `200 OK` with an `ETag`, every weekday of `shared` is `null`, and `devices` is empty
- When the parent sends `PUT` to the same path with that tag as `If-Match`, 120 for every weekday of `shared`, and an empty `devices`
- Then the response is `200 OK` with a new `ETag`
- When the parent sends `GET` again
- Then the response holds 120 for every weekday and the `ETag` of the `PUT` response

Observation: HTTP responses from the API.

### SRV-POL-02 A stale editor cannot overwrite a newer policy

Status: Automated: SRV_POL_02_PutPolicy_ReturnsPreconditionFailed_WhenTagIsStale
Source: E05-F02-S01

Preconditions:
- A parent has read the policy of a child and saved it once with 120 for every weekday.

Steps:
- When the parent sends `PUT` with 90 and the `ETag` of the first read as `If-Match`
- Then the response is `412 Precondition Failed`
- When the parent sends `GET`
- Then the policy still holds 120

Observation: HTTP responses from the API.

### SRV-POL-03 Unlinking a PC resets its limit

Status: Automated: SRV_POL_03_PutAccount_ResetsDeviceLimit_WhenAccountIsUnmappedAndMappedAgain
Source: E05-F02-S01

Preconditions:
- A paired PC has one account mapped to a child, and the policy limits that PC to 60 minutes a day.

Steps:
- When the parent sends `PUT /api/v1/devices/{deviceId}/accounts/{accountId}` with `"childId": null`
- And maps the account to the same child again
- Then `GET /api/v1/children/{childId}/policy` lists the PC with `null` for every weekday

Observation: HTTP responses from the API.

### SRV-POL-04 Another family finds nothing

Status: Automated: SRV_POL_04_GetPolicy_ReturnsNotFound_WhenParentIsOfOtherFamily, SRV_POL_04_PutPolicy_ReturnsNotFound_WhenParentIsOfOtherFamily
Source: E05-F02-S01

Preconditions:
- Two families, the first with a child.

Steps:
- When the second family's parent sends `GET` or `PUT` for the policy of the first family's child
- Then each response is `404 Not Found`

Observation: HTTP responses from the API.
