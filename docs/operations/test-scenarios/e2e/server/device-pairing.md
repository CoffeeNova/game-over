# Device pairing (server)

Source: [E04-F01-S01](../../../../backlog/epics/E04-devices.md). Format: [catalog README](../README.md). Setup: [local development](../../../local-development.md); requests: [API requests](../../../api-requests.md).

Start, pending, expired, and start-limit scenarios are runnable with the API and its database. Paired polling and device endpoints need confirmation in E04-F01-S02. Use a test RSA 2048 to 4096-bit key pair, never a production key. Do not copy active codes into logs or reports.

### SRV-PAIR-01 Start and poll a pending pairing

Status: Manual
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

Status: Manual
Source: E04-F01-S01

Preconditions:
- SRV-PAIR-01 started a pairing that remains unconfirmed.

Steps:
- Given the expiry time has passed
- When the client polls the pairing ID
- Then the response is `200` with `status` `expired` and no identity

Observation: HTTP response.

### SRV-PAIR-03 Start rate limit

Status: Manual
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

Status: Manual
Source: E04-F01-S01

Preconditions:
- E04-F01-S02 confirmation is available.
- A verified Owner or Admin has confirmed a pairing started with the test client's public key.

Steps:
- When the client polls the pairing ID
- Then the response is `200` with `status` `paired` and the device ID, subject, key ID, token endpoint, assertion audience, and scopes
- And the response contains no private key or token

Observation: HTTP response.

### SRV-PAIR-05 Read and update the paired device

Status: Manual
Source: E04-F01-S01

Preconditions:
- E04-F01-S02 confirmation is available and SRV-PAIR-04 paired a device.
- The client has a device token obtained with its private key.

Steps:
- When the client calls `GET /api/v1/devices/me` with the device token
- Then the response is `200` with its own device record
- When the client sends valid OS and client versions to `PUT /api/v1/devices/me/client` with the device token
- Then the response is `204`, and a subsequent `GET /api/v1/devices/me` returns those versions

Observation: HTTP responses.
