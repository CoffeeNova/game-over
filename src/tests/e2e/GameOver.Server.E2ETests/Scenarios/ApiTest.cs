using System.Net;
using System.Text.Json.Nodes;
using GameOver.Server.E2ETests.Api;
using GameOver.Server.E2ETests.Api.Models;
using GameOver.Server.E2ETests.Devices;
using GameOver.Server.E2ETests.Login;
using GameOver.Server.E2ETests.Parents;

namespace GameOver.Server.E2ETests.Scenarios;

public abstract class ApiTest
{
    private readonly List<ParentSession> _parents = [];
    private readonly List<SimulatedPc> _pcs = [];

    [OneTimeSetUp]
    public void RequireStack()
    {
        E2EStack.Require();
    }

    [OneTimeTearDown]
    public async Task DisposeCallers()
    {
        foreach (var pc in _pcs)
            pc.Dispose();
        await Cleanup.DisposeAll(_parents);
    }

    private protected static ApiClient Api => E2EStack.Api;

    private protected Task<ParentSession> NewParent(CancellationToken cancellationToken) =>
        NewParent(LoginV2.DefaultFirstName, cancellationToken);

    private protected async Task<ParentSession> NewParent(string firstName, CancellationToken cancellationToken)
    {
        var parent = await ParentSession.SignUp(firstName, cancellationToken);
        _parents.Add(parent);
        return parent;
    }

    private protected async Task<ParentSession> NewParentAccount(CancellationToken cancellationToken)
    {
        var parent = await NewParent(cancellationToken);
        var token = await parent.AccessToken(cancellationToken);
        await FamilySetup.CreateParentAccount(Api, token, cancellationToken);
        return parent;
    }

    private protected async Task<FamilyOwner> NewOwner(CancellationToken cancellationToken)
    {
        var parent = await NewParentAccount(cancellationToken);
        var token = await parent.AccessToken(cancellationToken);
        return new FamilyOwner(parent, await FamilySetup.CreateFamily(Api, token, cancellationToken));
    }

    private protected static async Task<ApiReply> Get(
        ParentSession parent,
        string path,
        CancellationToken cancellationToken
    )
    {
        var token = await parent.AccessToken(cancellationToken);
        return await Api.Get(path, token, cancellationToken);
    }

    private protected static async Task<ApiReply> Post(
        ParentSession parent,
        string path,
        object? body,
        CancellationToken cancellationToken
    )
    {
        var token = await parent.AccessToken(cancellationToken);
        return await Api.Post(path, token, body, cancellationToken);
    }

    private protected static async Task<ApiReply> Put(
        ParentSession parent,
        string path,
        object body,
        CancellationToken cancellationToken
    )
    {
        var token = await parent.AccessToken(cancellationToken);
        return await Api.Put(path, token, body, cancellationToken);
    }

    private protected static async Task<ApiReply> Delete(
        ParentSession parent,
        string path,
        CancellationToken cancellationToken
    )
    {
        var token = await parent.AccessToken(cancellationToken);
        return await Api.Delete(path, token, cancellationToken);
    }

    private protected SimulatedPc NewPc(string clientVersion = "1.0")
    {
        var pc = new SimulatedPc(Api, E2EStack.Http, clientVersion: clientVersion);
        _pcs.Add(pc);
        return pc;
    }

    private protected static void AssertCodeError(ApiReply reply)
    {
        reply.Status.ShouldBe(HttpStatusCode.BadRequest);
        reply.Json.GetProperty("errors").EnumerateObject().Select(error => error.Name).ShouldBe(["userCode"]);
    }

    private protected static string WithoutTraceId(ApiReply reply)
    {
        var body = JsonNode.Parse(reply.Content)!.AsObject();
        body.Remove("traceId");
        return body.ToJsonString();
    }

    private protected async Task<PairedPc> Pair(FamilyOwner owner, string name, CancellationToken cancellationToken)
    {
        var pc = NewPc();
        var pairing = await pc.Start(cancellationToken);
        var confirmed = await FamilySetup.Confirm(Api, owner, pairing.UserCode, name, cancellationToken);
        var device = confirmed.Require(HttpStatusCode.Created, "Confirming a pairing").Read<DeviceResponse>();
        var identity = await pc.ReadIdentity(cancellationToken);
        return new PairedPc(device.Id, identity, pc);
    }
}
