using GameOver.IdentityProvider.E2ETests.Oidc;
using Microsoft.Playwright;

namespace GameOver.IdentityProvider.E2ETests.Login;

internal sealed class LoginV2
{
    private readonly IPage _page;
    private readonly PasswordPacer _pacer;

    public LoginV2(IPage page, PasswordPacer pacer)
    {
        _page = page;
        _pacer = pacer;
    }

    public async Task Open(AuthorizationRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _page.GotoAsync(request.Url.ToString(), new PageGotoOptions { WaitUntil = WaitUntilState.NetworkIdle });
    }

    public async Task EnterLoginName(string email, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _page.GetByTestId("username-text-input").FillAsync(email);
        await _page.GetByTestId("submit-button").ClickAsync();
        await _page.GetByTestId("password-text-input").WaitForAsync();
    }

    public async Task<IResponse> SubmitPassword(string password, CancellationToken cancellationToken)
    {
        await _pacer.WaitTurn(cancellationToken);
        return await Submit(password, cancellationToken);
    }

    public async Task<IResponse> SubmitPasswordUnpaced(string password, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return await Submit(password, cancellationToken);
    }

    public async Task Register(string email, string password, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _page.GetByTestId("register-button").ClickAsync();
        await FillRegistration(email, cancellationToken);
        await _page.GetByTestId("submit-button").ClickAsync();
        await _page.GetByTestId("password-text-input").FillAsync(password);
        await _page.GetByTestId("password-confirm-text-input").FillAsync(password);
        await CheckLegalBoxes(cancellationToken);
        await _pacer.WaitTurn(cancellationToken);
        try
        {
            await _page.GetByTestId("submit-button").ClickAsync();
        }
        finally
        {
            _pacer.Record();
        }
        await _page.GetByTestId("code-text-input").WaitForAsync();
    }

    public async Task<bool> IsOnCodePage(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return await _page.GetByTestId("code-text-input").IsVisibleAsync();
    }

    public async Task EnterCode(string code, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _page.GetByTestId("code-text-input").FillAsync(code);
        await _page.GetByTestId("submit-button").ClickAsync();
    }

    public async Task<string?> ErrorText(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var error = _page.GetByTestId("error");
        await error.WaitForAsync();
        return await error.InnerTextAsync();
    }

    private async Task FillRegistration(string email, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _page.GetByTestId("firstname-text-input").FillAsync("E2E");
        await _page.GetByTestId("lastname-text-input").FillAsync("Parent");
        await _page.GetByTestId("email-text-input").FillAsync(email);
        await _page.GetByTestId("password-radio").ClickAsync();
    }

    private async Task CheckLegalBoxes(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var checkboxes = await _page.Locator("input[type=checkbox]").AllAsync();
        foreach (var checkbox in checkboxes)
        {
            if (await checkbox.IsVisibleAsync())
                await checkbox.CheckAsync();
        }
    }

    private async Task<IResponse> Submit(string password, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _page.GetByTestId("password-text-input").FillAsync(password);
        try
        {
            return await _page.RunAndWaitForResponseAsync(
                () => _page.GetByTestId("submit-button").ClickAsync(),
                response =>
                    response.Request.Method == "POST"
                    && new Uri(response.Url).AbsolutePath.EndsWith("/password", StringComparison.Ordinal)
            );
        }
        finally
        {
            _pacer.Record();
        }
    }
}
