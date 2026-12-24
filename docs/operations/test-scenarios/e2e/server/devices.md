# Devices (server)

Endpoints: `GET /api/v1/devices/me` and `PUT /api/v1/devices/me/client`. Source: [E04-F01-S01](../../../../backlog/epics/E04-devices.md). Format: [catalog README](../README.md).

These scenarios use pairing confirmation (E04-F01-S02) to create devices and obtain their tokens through the public API. `CurrentDeviceTests` in `GameOver.Host.IntegrationTests` covers the endpoints with a local test issuer.

### SRV-DEV-01 A device reads and reports its own versions

Status: Automated: SRV_DEV_01_GetDevicesMe_ReturnsOwnRecord_WhenFamilyHasTwoDevices, SRV_DEV_01_PutDevicesMeClient_ChangesOnlyOwnVersions_WhenFamilyHasTwoDevices
Source: E04-F01-S01

Preconditions:
- Two devices are paired to the same family through E04-F01-S02; each client holds its own device access token.
- The second device has `osVersion: "Windows 11"` and `clientVersion: "1.0"`.

Steps:
- When the first client sends `GET /api/v1/devices/me` with its device token
- Then the response is `200 OK` with its own `id`, `name`, `platform`, `osVersion`, `clientVersion`, and `createdAt`
- When the first client sends `PUT /api/v1/devices/me/client` with `osVersion: "Windows 11"` and `clientVersion: "2.0"`
- Then the response is `204 No Content`
- When each client sends `GET /api/v1/devices/me` with its own token
- Then the first response has `clientVersion: "2.0"` and the second has `clientVersion: "1.0"`; each response has its own device ID

Observation: HTTP responses from the API.

### SRV-DEV-02 Invalid reports and unauthorized callers are refused

Status: Automated: SRV_DEV_02_PutDevicesMeClient_ReturnsBadRequest_WhenOsVersionIsBlank, SRV_DEV_02_GetDevicesMe_ReturnsUnauthorized_WhenCallerIsParent, SRV_DEV_02_PutDevicesMeClient_ReturnsUnauthorized_WhenCallerIsParent
Source: E04-F01-S01

Preconditions:
- A device is paired through E04-F01-S02 and its client holds a device access token.
- A parent holds a valid parent access token.

Steps:
- Given the client reads and remembers its versions with `GET /api/v1/devices/me`
- When the client sends `PUT /api/v1/devices/me/client` with `osVersion: " "` and `clientVersion: "2.0"`
- Then the response is `400 Bad Request`
- When the parent sends `GET /api/v1/devices/me` and `PUT /api/v1/devices/me/client` with the parent token and valid versions
- Then both responses are `401 Unauthorized`
- When the device client reads its record again
- Then both versions are unchanged

Observation: HTTP responses from the API.

### SRV-DEV-03 Client reports are limited per device

Status: Automated: SRV_DEV_03_PutDevicesMeClient_ReturnsTooManyRequests_WhenReportIsSeventhInMinute, SRV_DEV_03_PutDevicesMeClient_ReturnsNoContent_WhenAnotherDeviceIsLimited
Source: E04-F01-S01

Preconditions:
- Two devices are paired through E04-F01-S02 and each client holds its own device access token.
- The API runs as one instance and neither device has sent a client report for at least one minute.

Steps:
- When the first client sends six valid `PUT /api/v1/devices/me/client` requests within one minute
- Then each response is `204 No Content`
- When it immediately sends a seventh valid report within the same window
- Then the response is `429 Too Many Requests` with a `Retry-After` header
- When the second client sends a valid report
- Then the response is `204 No Content`

Observation: HTTP responses from the API.
