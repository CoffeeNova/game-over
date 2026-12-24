# Device accounts (server)

Endpoints: `PUT /api/v1/devices/me/accounts`, `GET /api/v1/families/{familyId}/devices`, `GET /api/v1/devices/{deviceId}/accounts`, and `PUT /api/v1/devices/{deviceId}/accounts/{accountId}`. Source: [E04-F02-S01](../../../../backlog/epics/E04-devices.md). Format: [catalog README](../README.md).

These scenarios use pairing confirmation (E04-F01-S02) to create devices and obtain their tokens through the public API.

### SRV-ACC-01 A PC reports its accounts and a parent maps them

Status: Automated: SRV_ACC_01_PutDevicesMeAccounts_ListsAccountWithoutSid_WhenDeviceReports, SRV_ACC_01_PutAccount_MapsAccount_WhenChildIsOfFamily, SRV_ACC_01_PutAccount_UnmapsAccount_WhenChildIdIsNull
Source: E04-F02-S01

Preconditions:
- A parent has a family with one child, and one device paired to it.

Steps:
- When the device sends `PUT /api/v1/devices/me/accounts` with `{"accounts": [{"sid": "S-1-5-21-1-2-3-1001", "displayName": "Masha", "isAdmin": false}]}`
- Then the response is `204 No Content`
- When the parent sends `GET /api/v1/families/{familyId}/devices`
- Then the response is `200 OK` and holds the device
- When the parent sends `GET /api/v1/devices/{deviceId}/accounts`
- Then the response is `200 OK` with one account: `displayName: "Masha"`, `isAdmin: false`, `childId: null`, and no SID
- When the parent sends `PUT /api/v1/devices/{deviceId}/accounts/{accountId}` with the child's ID as `childId`
- Then the response is `204 No Content` and the list shows that `childId`
- When the parent sends the same request with `"childId": null`
- Then the response is `204 No Content` and the list shows `childId: null`

Observation: HTTP responses from the API.

### SRV-ACC-02 An account that disappears and returns keeps its mapping

Status: Automated: SRV_ACC_02_PutDevicesMeAccounts_HidesAccount_WhenReportOmitsIt, SRV_ACC_02_PutDevicesMeAccounts_KeepsIdAndChild_WhenAccountReturns
Source: E04-F02-S01

Preconditions:
- A device has reported two accounts, and one of them is mapped to a child.

Steps:
- When the device reports only the other account
- Then the parent's account list no longer shows the mapped one
- When the device reports both accounts again
- Then the list shows the returned account with the same `id` and `childId`

Observation: HTTP responses from the API.

### SRV-ACC-03 Removing a child unmaps its accounts

Status: Automated: SRV_ACC_03_DeleteChild_UnmapsOnlyItsAccount_WhenTwoChildrenAreMapped
Source: E04-F02-S01

Preconditions:
- A family has two children, and a device has one account mapped to each.

Steps:
- When the parent sends `DELETE /api/v1/families/{familyId}/children/{childId}` for the first child
- Then the response is `204 No Content`
- When the parent reads the accounts of the device
- Then the first child's account has `childId: null` and the other keeps its mapping

Observation: HTTP responses from the API.

### SRV-ACC-04 Another family finds nothing

Status: Automated: SRV_ACC_04_GetFamilyDevices_ReturnsNotFound_WhenParentIsOfOtherFamily, SRV_ACC_04_GetDeviceAccounts_ReturnsNotFound_WhenParentIsOfOtherFamily, SRV_ACC_04_PutAccount_ReturnsNotFound_WhenParentIsOfOtherFamily, SRV_ACC_04_PutAccount_ReturnsNotFound_WhenChildIsOfOtherFamily
Source: E04-F02-S01

Preconditions:
- Two families, each with a parent, a child, and a device that has reported an account.

Steps:
- When the second parent sends `GET /api/v1/families/{familyId}/devices` for the first family
- Then the response is `404 Not Found`
- When the second parent reads or maps the accounts of the first family's device
- Then each response is `404 Not Found`
- When the first parent maps their account to the second family's child
- Then the response is `404 Not Found`

Observation: HTTP responses from the API.
