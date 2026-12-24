using System.Text.Json.Nodes;

internal sealed class ParentCommand
{
    private readonly StateStore _store;

    public ParentCommand(StateStore store) => _store = store;

    // Saves after every step, so that down also removes a parent whose creation stopped halfway.
    public async Task<int> Run(ParentInvocation invocation, CancellationToken cancellationToken)
    {
        var (number, userId) = await CreateUser(cancellationToken);
        var tokens = await ParentSignIn.SignIn(userId, cancellationToken);
        await Save(number, parent => parent.Keep(tokens), cancellationToken);

        using var api = new ApiClient(tokens.AccessToken);
        var account = await api.Post("Creating the parent", "/api/v1/parents", null, cancellationToken);
        var parentId = account.Text("parentId");
        await Save(number, parent => parent.ParentId = parentId, cancellationToken);
        Report.Line($"parent {number}", parentId);

        if (invocation.WithFamily)
            await CreateFamily(api, number, cancellationToken);
        return 0;
    }

    // Under the lock: a down that runs at the same time either sees the user or prevents it.
    private Task<(int Number, string UserId)> CreateUser(CancellationToken cancellationToken) =>
        _store.Update(
            async state =>
            {
                ApiHost.RequireRunning(state);
                var number = state.Parents.Count + 1;
                var userId = await ZitadelUsers.Create(number, cancellationToken);
                state.Parents.Add(new TestParent { UserId = userId });
                return (number, userId);
            },
            cancellationToken
        );

    private async Task CreateFamily(ApiClient api, int number, CancellationToken cancellationToken)
    {
        var body = new JsonObject { ["name"] = $"Test family {number}", ["timeZone"] = "Europe/Madrid" };
        var family = await api.Post("Creating the family", "/api/v1/families", body, cancellationToken);
        var familyId = family.Text("id");
        await Save(number, parent => parent.FamilyId = familyId, cancellationToken);
        Report.Line("family", familyId);
    }

    private Task Save(int number, Action<TestParent> change, CancellationToken cancellationToken) =>
        _store.Update(state => change(state.Parent(number)), cancellationToken);
}
