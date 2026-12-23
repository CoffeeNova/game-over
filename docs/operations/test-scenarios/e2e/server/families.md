# Families (server)

Endpoints: `POST /api/v1/families`, `GET /api/v1/families`, `GET /api/v1/families/{familyId}`, and the child profile routes below. Source: [E03-F01-S01 and E03-F02-S01](../../../../backlog/epics/E03-family.md). Format: [catalog README](../README.md).

These scenarios are automated by `FamilyEndpointsTests` and `ChildEndpointsTests` (`GameOver.Host.IntegrationTests/Families/`). The tests fake the identity provider (`TestIssuer`) and use PostgreSQL in Docker. Run `dotnet test --project tests/integration/GameOver.Host.IntegrationTests/GameOver.Host.IntegrationTests.csproj --filter "FamilyEndpointsTests|ChildEndpointsTests"` from `src/`.

### SRV-FAM-01 A verified parent creates and reads a family

Status: Automated: SRV_FAM_01_PostFamilies_ReturnsFamilyWithOwner_WhenParentIsVerified
Source: E03-F01-S01

Preconditions:
- A parent account whose email is verified, with no family yet.

Steps:
- When the client sends `POST /api/v1/families` with `name: "Smith"` and `timeZone: "Europe/Berlin"`
- Then the response is `201 Created`, `Location` is `/api/v1/families/{id}`, and the body has one member with role `"Owner"`, the caller's login and email, and an empty `children` array
- When the client sends `GET /api/v1/families/{id}` with the same access token
- Then the response is `200 OK` with the same family, the same member, and an empty `children` array

Observation: HTTP responses from the API. The read step is also covered by `FamilyEndpointsTests.GetFamily_ReturnsMembersWithLoginAndEmail_WhenCallerIsMember`.

### SRV-FAM-02 An unverified parent cannot create a family

Status: Automated: SRV_FAM_02_PostFamilies_ReturnsForbidden_WhenEmailIsUnverified, SRV_FAM_02_GetFamilies_ReturnsEmptyList_WhenRefusedParentVerifiesEmail
Source: E03-F01-S01

Preconditions:
- A parent account whose email is not verified.

Steps:
- When the client sends `POST /api/v1/families` with a valid name and time zone
- Then the response is `403 Forbidden` with problem `type: "email-verification-required"`
- When the client's email is verified afterwards and it sends `GET /api/v1/families`
- Then the response is `200 OK` with an empty list: nothing was created

Observation: HTTP responses from the API.

### SRV-FAM-03 A second family for the same parent is refused

Status: Automated: SRV_FAM_03_PostFamilies_ReturnsConflict_WhenParentHasFamily
Source: E03-F01-S01

Preconditions:
- A verified parent who already created a family.

Steps:
- When the client sends `POST /api/v1/families` again with a different name
- Then the response is `409 Conflict`
- And `GET /api/v1/families` still lists only the first family

Observation: HTTP responses from the API.

### SRV-FAM-04 A parent cannot read another family

Status: Automated: SRV_FAM_04_GetFamily_ReturnsNotFound_WhenParentIsOfOtherFamily
Source: E03-F01-S01

Preconditions:
- A family created by one parent; another verified parent with no membership in it.

Steps:
- When the other parent sends `GET /api/v1/families/{id}` for the first family's ID
- Then the response is `404 Not Found`

Observation: HTTP responses from the API.

### SRV-FAM-05 A parent manages a child profile

Status: Automated: SRV_FAM_05_PostChildren_ReturnsCreated_WhenProfileIsValid, SRV_FAM_05_PutChild_ReplacesProfile_WhenAvatarIsNull, SRV_FAM_05_DeleteChild_RemovesChild_WhenChildExists
Source: E03-F02-S01

Preconditions:
- A parent with a family and a valid parent access token.

Steps:
- When the parent sends `POST /api/v1/families/{familyId}/children` with `displayName: "Anna"` and `avatar: "fox"`
- Then the response is `201 Created` with the child URL in `Location` and the profile in the body
- When the parent sends `GET` to that URL, then the response is `200 OK` with the profile
- When the parent sends `PUT` to that URL with `displayName: "Annie"` and `avatar: null`, then the response is `200 OK` with the new name and no avatar
- When the parent sends `DELETE` to that URL, then the response is `204 No Content`
- Then `GET` at the child URL returns `404`, and the family response no longer lists the child

Observation: HTTP responses from the API. Creation, reads, and updates are covered by `ChildEndpointsTests.PostChildren_ReturnsCreated_WhenRequestIsValid`, `ChildEndpointsTests.GetChild_ReturnsChild_WhenCallerIsMember`, and `ChildEndpointsTests.PutChild_ClearsAvatar_WhenAvatarIsNull`.

### SRV-FAM-06 A parent cannot access another family's child

Status: Automated: SRV_FAM_06_GetChild_ReturnsNotFound_WhenParentIsOfOtherFamily, SRV_FAM_06_PutChild_ReturnsNotFound_WhenParentIsOfOtherFamily, SRV_FAM_06_DeleteChild_ReturnsNotFound_WhenParentIsOfOtherFamily
Source: E03-F02-S01

Preconditions:
- Two parents in separate families. The first family has a child profile.

Steps:
- When the second parent sends `GET`, `PUT`, or `DELETE` to `/api/v1/families/{firstFamilyId}/children/{childId}`
- Then each response is `404 Not Found`
- Then the first parent can still read the unchanged profile

Observation: HTTP responses from the API. The write attempts are covered by `ChildEndpointsTests.PutChild_ReturnsNotFound_WhenParentIsOfOtherFamily` and `ChildEndpointsTests.DeleteChild_ReturnsNotFound_WhenParentIsOfOtherFamily`.
