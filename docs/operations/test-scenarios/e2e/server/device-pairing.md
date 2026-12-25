# Device pairing (server)

Source: [E04-F01-S01 and E04-F01-S02](../../../../backlog/epics/E04-devices.md). Format: [catalog README](../README.md). Setup: [local development](../../../server-development.md); requests: [API requests](../../../api-requests.md).

Start, pending, expired, and start-limit scenarios are runnable with the API and its database. Preview, confirmation, paired polling, and device endpoints need a verified Owner or Admin token (`parentAccessToken`) and the family ID. Use a test RSA 2048 to 4096-bit key pair, never a production key. Do not copy active codes into logs or reports.

### SRV-PAIR-01 Start and poll a pending pairing

Status: Automated: SRV_PAIR_01_PostPairingRequests_ReturnsCodeAndExpiry_WhenKeyIsValid, SRV_PAIR_01_GetPairingRequest_ReturnsPending_WhenNotConfirmed
Source: E04-F01-S01

Preconditions:
- The API and database are running with migrations applied.
- A test client holds an RSA public key in PEM SubjectPublicKeyInfo format.

Steps:
- When the client anonymously posts the public key, `Windows 11`, and `1.2.3` to `POST /api/v1/devices/pairing-requests`
- Then the response is `201` with a pairing ID, an eight-character display code, an expiry 10 minutes after start, and an interval of 5 seconds
- When the client anonymously polls `GET /api/v1/devices/pairing-requests/{pairingId}`
- Then the response is `200` with `status` `pending`, the expiry, and interval `5`, without identity information

Observation: HTTP responses; keep the code out of logs and reports.

### SRV-PAIR-02 Poll an expired pairing

Status: Automated: SRV_PAIR_02_GetPairingRequest_ReturnsExpired_WhenTenMinutesPassed
Source: E04-F01-S01

Preconditions:
- SRV-PAIR-01 started a pairing that remains unconfirmed.

Steps:
- Given the expiry time has passed
- When the client polls the pairing ID
- Then the response is `200` with `status` `expired` and no identity

Observation: HTTP response.

### SRV-PAIR-03 Start rate limit

Status: Automated: SRV_PAIR_03_PostPairingRequests_ReturnsTooManyRequests_WhenStartIsTwentyFirstFromNetwork
Source: E04-F01-S01

Preconditions:
- The API has a fresh start-limit partition for the client's network and capacity for 20 requests.
- The client holds a valid test public key.

Steps:
- When the client sends 20 valid start requests from one network within 10 minutes
- Then each response is `201`
- When the client sends another valid start request from that network before the window resets
- Then the response is `429` with `Retry-After`

Observation: HTTP statuses and response header; do not log start bodies.

### SRV-PAIR-04 Poll a confirmed pairing

Status: Automated: SRV_PAIR_04_GetPairingRequest_ReturnsIdentity_WhenConfirmed
Source: E04-F01-S01

Preconditions:
- A verified Owner or Admin has confirmed a pairing started with the test client's public key.

Steps:
- When the client polls the pairing ID
- Then the response is `200` with `status` `paired` and the device ID, subject, key ID, token endpoint, assertion audience, and scopes
- And the response contains no private key or token

Observation: HTTP response.

### SRV-PAIR-05 Read and update the paired device

Status: Automated: SRV_PAIR_05_GetDevicesMe_ReturnsOwnRecord_WhenDeviceIsPaired, SRV_PAIR_05_PutDevicesMeClient_ReplacesVersions_WhenVersionsAreValid
Source: E04-F01-S01

Preconditions:
- SRV-PAIR-04 paired a device.
- The client has a device token obtained with its private key.

Steps:
- When the client calls `GET /api/v1/devices/me` with the device token
- Then the response is `200` with its own device record
- When the client sends valid OS and client versions to `PUT /api/v1/devices/me/client` with the device token
- Then the response is `204`, and a subsequent `GET /api/v1/devices/me` returns those versions

Observation: HTTP responses.

### SRV-PAIR-06 Preview a pairing

Status: Automated: SRV_PAIR_06_PostPreview_ReturnsReportedVersions_WhenCodeIsLowercaseWithSpace, SRV_PAIR_06_PostPreview_ReturnsCodeError_WhenCodeIsUnknown
Source: E04-F01-S02

Preconditions:
- A test client started a pairing (SRV-PAIR-01) and a verified Owner or Admin of a family holds a parent token.

Steps:
- When the parent posts the family ID and the displayed code (lowercase, with a space instead of the dash) to `POST /api/v1/devices/pairings/preview`
- Then the response is `200` with the OS version, client version, and start time the client reported
- And a poll of the pairing still returns `pending`
- When the parent posts a code that no PC started
- Then the response is `400` with the error text on the field `userCode`

Observation: HTTP responses; keep codes out of logs and reports.

### SRV-PAIR-07 Confirm a pairing

Status: Automated: SRV_PAIR_07_PostPairings_CreatesDevice_WhenCodeIsValid, SRV_PAIR_07_PostPairings_ReturnsSameDevice_WhenSameParentRepeats, SRV_PAIR_07_PostPairings_ReturnsNotFound_WhenParentIsOfOtherFamily
Source: E04-F01-S02

Preconditions:
- As SRV-PAIR-06.

Steps:
- When the parent posts the family ID, the code, and a device name to `POST /api/v1/devices/pairings`
- Then the response is `201` with the new device (ID, name, platform `Windows`, versions, creation time)
- And the next poll of the pairing returns `paired` (SRV-PAIR-04)
- When the same parent repeats the request
- Then the response is `201` with the same device and no second device exists
- When a parent of another family posts the family ID and a code
- Then the response is `404`

Observation: HTTP responses; the device list of the family holds one device.

### SRV-PAIR-08 Unusable codes give one error

Status: Automated: SRV_PAIR_08_PostPairings_ReturnsSameError_WhenCodeIsUnusable
Source: E04-F01-S02

Preconditions:
- A verified parent holds a token. One code is unknown, one expired, and one already confirmed by another parent.

Steps:
- When the parent confirms each of the three codes and a malformed code
- Then each response is `400` with the same body on the field `userCode`, apart from the trace ID

Observation: HTTP response bodies.

### SRV-PAIR-09 Retry after a provider failure

Status: Automated: SRV_PAIR_09_PostPairings_ReturnsServiceUnavailable_WhenProviderIsDown, SRV_PAIR_09_PostPairings_ReturnsCreated_WhenProviderRecovers, SRV_PAIR_09_PostPairings_EndsPairing_WhenProviderFailsThirdTime, SRV_PAIR_09_PostPairings_ReturnsCodeError_WhenAttemptsAreUsedUp
Source: E04-F01-S02

Preconditions:
- The identity provider is stopped or unreachable for the API, and a pairing is started.

Steps:
- When the parent confirms the code
- Then the response is `503` with `remainingAttempts` `2`, and a poll still returns `pending`
- When the provider is reachable again and the same parent confirms the code
- Then the response is `201`
- When the provider fails three times in a row instead
- Then the third response has `remainingAttempts` `0`, and the next confirmation gives the identical code error and the poll returns `expired`

Observation: HTTP responses. Do not retry by script: each failure uses one of 3 attempts. After the third failure the cleanup job deactivates the identity (hourly).

### SRV-PAIR-10 Failed attempt limit

Status: Automated: SRV_PAIR_10_PostPairings_ReturnsTooManyRequests_WhenTenAttemptsFailed, SRV_PAIR_10_PostPreview_ReturnsVersions_WhenAnotherParentIsLimited
Source: E04-F01-S02

Preconditions:
- A verified parent with a fresh limit partition.

Steps:
- When the parent sends 10 requests with unknown codes to preview or confirm within 10 minutes
- Then each response is `400`
- When the parent sends an eleventh request, also with a valid code
- Then the response is `429` with `Retry-After`, and the code is not read
- And another parent is still served

Observation: HTTP statuses and header. The attempt limits are per API instance.

### SRV-PAIR-11 A second parent of the family gets the code error

Status: Planned: E03-F03
Source: E04-F01-S02

Preconditions:
- A family has two verified parents who are Owner or Admin, and one of them confirmed a pairing.

Steps:
- When the second parent posts the family ID, the same code, and a device name to `POST /api/v1/devices/pairings`
- Then the response is `400` with the same `userCode` error as in SRV-PAIR-08
- And the family still has one device

Observation: HTTP responses. A second parent can join a family only with E03-F03; until then `PairingCodeErrorTests` covers the behavior.