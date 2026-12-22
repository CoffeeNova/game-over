using System.Diagnostics;
using GameOver.BuildingBlocks.Api;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Api.RateLimiting;
using GameOver.Devices.Application;
using GameOver.Devices.Application.Accounts.GetDeviceAccounts;
using GameOver.Devices.Application.Accounts.MapAccount;
using GameOver.Devices.Application.Accounts.ReportAccounts;
using GameOver.Devices.Domain.Accounts;
using GameOver.Shared.Contracts.Devices;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace GameOver.Devices.Api.Accounts;

internal static class AccountEndpoints
{
    // Fits the longest list with every character of every name escaped.
    private const int ReportBodyLimit = 131072;
    private const string DeviceAccountsRoute = "/devices/{deviceId:guid}/accounts";

    extension(RouteGroupBuilder group)
    {
        public RouteGroupBuilder MapAccountEndpoints()
        {
            group
                .MapPut("/devices/me/accounts", Report)
                .RequireAuthorization(DeviceAccessPolicies.DeviceToken)
                .WithTags(DevicesApiTags.Devices)
                .WithMetadata(new RequestSizeLimitAttribute(ReportBodyLimit))
                .RequireRateLimiting(DeviceRateLimits.AccountsReport)
                .Produces(StatusCodes.Status401Unauthorized)
                .Produces(StatusCodes.Status413PayloadTooLarge)
                .Produces(StatusCodes.Status429TooManyRequests);
            MapParentCall(group.MapGet(DeviceAccountsRoute, List));
            MapParentCall(group.MapPut($"{DeviceAccountsRoute}/{{accountId:guid}}", Map));
            return group;
        }
    }

    private static void MapParentCall(RouteHandlerBuilder route) =>
        route
            .RequireAuthorization(DeviceAccessPolicies.ParentAccount)
            .WithTags(DevicesApiTags.Devices)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

    private static async Task<Results<Ok<DeviceAccountResponse[]>, NotFound>> List(
        Guid deviceId,
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        var result = await mediator.Send(new GetDeviceAccountsQuery(deviceId), cancellationToken);
        return result switch
        {
            DeviceAccountsModel model => TypedResults.Ok<DeviceAccountResponse[]>([
                .. model.Accounts.Select(AccountResponseMapper.ToResponse),
            ]),
            NotFoundError => TypedResults.NotFound(),
            null => throw new UnreachableException(),
        };
    }

    private static async Task<Results<NoContent, ValidationProblem, NotFound>> Map(
        Guid deviceId,
        Guid accountId,
        MapAccountRequest request,
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        var result = await mediator.Send(
            new MapAccountCommand(deviceId, accountId, request.ChildId),
            cancellationToken
        );
        return result switch
        {
            AccountMapped => TypedResults.NoContent(),
            NotFoundError => TypedResults.NotFound(),
            null => throw new UnreachableException(),
        };
    }

    private static async Task<Results<NoContent, ValidationProblem, NotFound>> Report(
        ReportAccountsRequest request,
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        // The JSON reader accepts a null item, and built-in validation skips it.
        // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract : a JSON array can hold null
        if (request.Accounts.Any(account => account is null))
            return NullAccount();

        var command = new ReportAccountsCommand([.. request.Accounts.Select(ToReport)]);
        var result = await mediator.Send(command, cancellationToken);
        return result switch
        {
            AccountsReported => TypedResults.NoContent(),
            ValidationError error => TypedResults.ValidationProblem(ValidationProblems.From(error)),
            NotFoundError => TypedResults.NotFound(),
            null => throw new UnreachableException(),
        };
    }

    private static AccountReport ToReport(ReportedAccount account) =>
        new(account.Sid, account.DisplayName, account.IsAdmin);

    private static ValidationProblem NullAccount() =>
        TypedResults.ValidationProblem(
            new Dictionary<string, string[]> { ["accounts"] = ["An account must not be null."] }
        );
}
