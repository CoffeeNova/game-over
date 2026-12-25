#!/usr/bin/env -S dotnet --
// Runs a separate test environment of the server: API, empty database, parents, and simulated PCs. Development only.
// Usage and steps: docs/operations/server-development.md#test-environment
#:include shared/Command.cs
#:include shared/ContainerFile.cs
#:include shared/DevEnvironment.cs
#:include shared/Report.cs
#:include shared/Repository.cs
#:include shared/UserSecrets.cs
#:include dev-test/ApiClient.cs
#:include dev-test/ApiHost.cs
#:include dev-test/BruCommand.cs
#:include dev-test/BrunoEnvironment.cs
#:include dev-test/Checkout.cs
#:include dev-test/CommandLine.cs
#:include dev-test/ComposeStack.cs
#:include dev-test/DeviceTokens.cs
#:include dev-test/DownCommand.cs
#:include dev-test/FakeDeviceCommand.cs
#:include dev-test/LocalHttp.cs
#:include dev-test/ParentCommand.cs
#:include dev-test/ParentSignIn.cs
#:include dev-test/ScriptFailure.cs
#:include dev-test/Settings.cs
#:include dev-test/StateStore.cs
#:include dev-test/StatusCommand.cs
#:include dev-test/TestDatabase.cs
#:include dev-test/TestState.cs
#:include dev-test/TestTokens.cs
#:include dev-test/UpCommand.cs
#:include dev-test/ZitadelTokens.cs
#:include dev-test/ZitadelUsers.cs

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    cancellation.Cancel();
};
return await Script.Run(args, cancellation.Token);

internal static class Script
{
    public static async Task<int> Run(string[] args, CancellationToken cancellationToken)
    {
        if (CommandLine.Parse(args) is not { } invocation)
        {
            Console.Error.WriteLine(CommandLine.Usage);
            return 2;
        }

        try
        {
            return await Execute(invocation, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            Console.Error.WriteLine("Stopped. The down command removes what was created so far.");
            return 1;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception.Message);
            return 1;
        }
    }

    private static async Task<int> Execute(Invocation invocation, CancellationToken cancellationToken)
    {
        var checkout = await Checkout.Find(cancellationToken);
        var store = new StateStore(checkout);
        var api = new ApiHost(checkout, store);
        return invocation switch
        {
            UpInvocation => await new UpCommand(checkout, store, api).Run(cancellationToken),
            CleanupInvocation => await api.RunCleanup(cancellationToken),
            StatusInvocation => await new StatusCommand(store).Run(cancellationToken),
            DownInvocation => await new DownCommand(checkout, store).Run(cancellationToken),
            ParentInvocation parent => await new ParentCommand(store).Run(parent, cancellationToken),
            PairInvocation pair => await new FakeDeviceCommand(store).Pair(pair.Parent, cancellationToken),
            StartPairingInvocation => await new FakeDeviceCommand(store).StartOnly(cancellationToken),
            FinishPairingInvocation finish => await new FakeDeviceCommand(store).Finish(
                finish.Device,
                cancellationToken
            ),
            BruInvocation bru => await new BruCommand(checkout, store).Run(bru, cancellationToken),
        };
    }
}
