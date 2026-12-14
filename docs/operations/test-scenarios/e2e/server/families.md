# Families (server)

Endpoints: `POST /api/v1/families`, `GET /api/v1/families`, `GET /api/v1/families/{familyId}`. Source: [E03-F01-S01](../../../../backlog/epics/E03-family.md). Format: [catalog README](../README.md).

These scenarios are automated by `FamilyEndpointsTests` (`GameOver.Host.IntegrationTests/Families/`), which fakes the identity provider (`TestIssuer`) instead of running against the dev compose stack, so no manual setup is needed to run them: `dotnet test --project tests/integration/GameOver.Host.IntegrationTests/GameOver.Host.IntegrationTests.csproj --filter FamilyEndpointsTests` from `src/`.

### SRV-FAM-01 A verified parent creates and reads a family

Status: Automated: FamilyEndpointsTests.PostFamilies_ReturnsCreatedWithOwner_WhenParentIsVerified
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

Status: Automated: FamilyEndpointsTests.PostFamilies_ReturnsForbidden_WhenEmailIsUnverified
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

Status: Automated: FamilyEndpointsTests.PostFamilies_ReturnsConflict_WhenParentAlreadyHasFamily
Source: E03-F01-S01

Preconditions:
- A verified parent who already created a family.

Steps:
- When the client sends `POST /api/v1/families` again with a different name
- Then the response is `409 Conflict`
- And `GET /api/v1/families` still lists only the first family

Observation: HTTP responses from the API.

### SRV-FAM-04 A parent cannot read another family

Status: Automated: FamilyEndpointsTests.GetFamily_ReturnsNotFound_WhenParentIsOfOtherFamily
Source: E03-F01-S01

Preconditions:
- A family created by one parent; another verified parent with no membership in it.

Steps:
- When the other parent sends `GET /api/v1/families/{id}` for the first family's ID
- Then the response is `404 Not Found`

Observation: HTTP responses from the API.
