using GameOver.Server.E2ETests.Oidc;
using Microsoft.Playwright;

namespace GameOver.Server.E2ETests.Login;

internal sealed class LoginV2
{
    internal const string DefaultFirstName = "E2E";

    private readonly IPage _page;
    private readonly PasswordPacer _pacer;
    private readonly ClientPageWatch _clientPage;
    private readonly TimeSpan _secondPostTimeout;

    public LoginV2(IPage page, PasswordPacer pacer, TimeSpan? secondPostTimeout = null)
    {
        _page = page;
        _pacer = pacer;
        _clientPage = new ClientPageWatch(page);
        _secondPostTimeout = secondPostTimeout ?? TimeSpan.FromSeconds(15);
    }

    public Task Open(AuthorizationRequest request, CancellationToken cancellationToken) =>
        Navigate(request.Url, cancellationToken);

    public async Task Navigate(Uri url, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _clientPage.WaitUntilSettled(cancellationToken);
        await Goto(url);
    }

    public async Task<LoginPageState> ReadState(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var error = _page.GetByTestId(TestIds.Error);
        string? errorText = null;
        if (await error.IsVisibleAsync())
        {
            errorText = await error.InnerTextAsync();
            errorText = errorText.Trim();
        }
        var ids = await VisibleTestIds(cancellationToken);
        return new LoginPageState(new Uri(_page.Url).AbsolutePath, errorText, ids);
    }

    public async Task ChooseAccount(string loginName, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _page.GetByText(loginName, new PageGetByTextOptions { Exact = true }).ClickAsync();
        await _page.GetByTestId(TestIds.Password).WaitForAsync();
    }

    public async Task EnterLoginName(string email, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _page.GetByTestId("username-text-input").FillAsync(email);
        await _page.GetByTestId(TestIds.Submit).ClickAsync();
        await _page.GetByTestId(TestIds.Password).WaitForAsync();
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

    public async Task SubmitRefusedPassword(string password, CancellationToken cancellationToken)
    {
        var response = await SubmitPassword(password, cancellationToken);
        response.Status.ShouldNotBe(429);
        var error = await ErrorText(cancellationToken);
        error.ShouldNotBeNullOrWhiteSpace();
    }

    public Task Register(string email, string password, CancellationToken cancellationToken) =>
        Register(email, password, DefaultFirstName, cancellationToken);

    public async Task Register(string email, string password, string firstName, CancellationToken cancellationToken)
    {
        if (!await TryRegister(email, password, firstName, cancellationToken))
            throw new InvalidOperationException("Login V2 showed an error instead of the code page.");
    }

    // False when Login V2 shows an error instead of the code page; the user can exist nevertheless.
    public async Task<bool> TryRegister(
        string email,
        string password,
        string firstName,
        CancellationToken cancellationToken
    )
    {
        await SubmitRegistration(email, password, firstName, cancellationToken);
        var code = _page.GetByTestId(TestIds.Code);
        await WaitFor(code.Or(RegistrationError), cancellationToken);
        return await code.IsVisibleAsync();
    }

    public Task WaitForCodePage(CancellationToken cancellationToken) =>
        WaitFor(_page.GetByTestId(TestIds.Code), cancellationToken);

    public async Task<string> RegisterExpectingRefusal(
        string email,
        string password,
        CancellationToken cancellationToken
    )
    {
        await SubmitRegistration(email, password, DefaultFirstName, cancellationToken);
        await RegistrationError.WaitForAsync();
        var text = await RegistrationError.InnerTextAsync();
        return text.Trim();
    }

    public async Task RequestPasswordReset(CancellationToken cancellationToken)
    {
        await PacedPost("reset-button", cancellationToken);
        await _page.GetByTestId(TestIds.PasswordSet).WaitForAsync();
    }

    public async Task SetNewPassword(string code, string password, CancellationToken cancellationToken)
    {
        await FillNewPassword(code, password, cancellationToken);
        await Paced(() => SubmitNewPassword(cancellationToken), cancellationToken);
    }

    public async Task<bool> IsOnCodePage(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return await _page.GetByTestId(TestIds.Code).IsVisibleAsync();
    }

    public async Task EnterCode(string code, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _page.GetByTestId(TestIds.Code).FillAsync(code);
        await _page.GetByTestId(TestIds.Submit).ClickAsync();
    }

    public async Task<string?> ErrorText(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var error = _page.GetByTestId(TestIds.Error);
        await error.WaitForAsync();
        return await error.InnerTextAsync();
    }

    // Login V2's registration alert has neither a role nor a test ID, and the code page shows a hint with the same
    // markup, so the form is found by its password confirmation.
    private ILocator RegistrationError =>
        _page.Locator("form:has([data-testid='password-confirm-text-input']) > div.border > span");

    // A timeout names the page by path and test IDs only: its URL can hold an email and a code.
    private async Task WaitFor(ILocator codePage, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            await codePage.WaitForAsync();
        }
        catch (TimeoutException exception)
        {
            var state = await ReadState(cancellationToken);
            var ids = string.Join(", ", state.VisibleTestIds);
            throw new TimeoutException($"The code page did not appear. Page: {state.Path}, visible: {ids}.", exception);
        }
    }

    private async Task Goto(Uri url)
    {
        using var watch = new ClientNavigationWatch(_page);
        try
        {
            await _page.GotoAsync(url.ToString(), new PageGotoOptions { WaitUntil = WaitUntilState.NetworkIdle });
        }
        catch (PlaywrightException) when (watch.ClientFailed)
        {
            // The client origin has no listener; RedirectCapture already recorded the redirect.
        }
    }

    private async Task SubmitRegistration(
        string email,
        string password,
        string firstName,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _page.GetByTestId("register-button").ClickAsync();
        await FillRegistration(email, firstName, cancellationToken);
        await _page.GetByTestId(TestIds.Submit).ClickAsync();
        await SubmitRegistrationPassword(password, cancellationToken);
    }

    private async Task SubmitRegistrationPassword(string password, CancellationToken cancellationToken)
    {
        await _page.GetByTestId(TestIds.Password).FillAsync(password);
        await _page.GetByTestId("password-confirm-text-input").FillAsync(password);
        await CheckLegalBoxes(cancellationToken);
        await PacedPost(TestIds.Submit, cancellationToken);
    }

    private async Task<IReadOnlyList<string>> VisibleTestIds(CancellationToken cancellationToken)
    {
        List<string> ids = [];
        var elements = await _page.Locator("[data-testid]").AllAsync();
        foreach (var element in elements)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (await element.IsVisibleAsync() && await element.GetAttributeAsync("data-testid") is { } id)
                ids.Add(id);
        }
        ids.Sort(StringComparer.Ordinal);
        return ids;
    }

    private async Task FillRegistration(string email, string firstName, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _page.GetByTestId("firstname-text-input").FillAsync(firstName);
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

    private async Task FillNewPassword(string code, string password, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _page.GetByTestId(TestIds.Code).FillAsync(code);
        await _page.GetByTestId(TestIds.PasswordSet).FillAsync(password);
        await _page.GetByTestId("password-set-confirm-text-input").FillAsync(password);
    }

    private async Task SubmitNewPassword(CancellationToken cancellationToken)
    {
        using var secondPost = new SecondResponseWatch(_page, IsPasswordSetPost);
        await _page.RunAndWaitForResponseAsync(() => _page.GetByTestId(TestIds.Submit).ClickAsync(), IsPasswordSetPost);
        // After a successful change, Login V2's set-password form signs in with a second post to the same URL, and
        // the proxy rate-limits that post like a password step, so the pacer has to count from it.
        if (!await secondPost.Wait(_secondPostTimeout, cancellationToken))
            throw new TimeoutException("The set-password form did not send its sign-in post after the change.");
    }

    // The proxy counts a password step when the post arrives, which can be long after the click.
    private async Task PacedPost(string buttonId, CancellationToken cancellationToken)
    {
        await _pacer.WaitTurn(cancellationToken);
        var response = await PostPasswordStep(buttonId);
        if (response.Status == 429)
            throw new InvalidOperationException("The identity proxy refused a paced password step with 429.");
    }

    private Task<IResponse> PostPasswordStep(string buttonId) =>
        Recorded(() =>
            _page.RunAndWaitForResponseAsync(
                () => _page.GetByTestId(buttonId).ClickAsync(),
                response => IsPost(response, "/password")
            )
        );

    private async Task Paced(Func<Task> action, CancellationToken cancellationToken)
    {
        await _pacer.WaitTurn(cancellationToken);
        await Recorded(action);
    }

    private async Task Recorded(Func<Task> action)
    {
        try
        {
            await action();
        }
        finally
        {
            _pacer.Record();
        }
    }

    private async Task<T> Recorded<T>(Func<Task<T>> action)
    {
        try
        {
            return await action();
        }
        finally
        {
            _pacer.Record();
        }
    }

    private static bool IsPasswordSetPost(IResponse response) => IsPost(response, "/password/set");

    private static bool IsPost(IResponse response, string pathSuffix) =>
        response.Request.Method == "POST"
        && new Uri(response.Url).AbsolutePath.EndsWith(pathSuffix, StringComparison.Ordinal);

    private async Task<IResponse> Submit(string password, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _page.GetByTestId(TestIds.Password).FillAsync(password);
        return await PostPasswordStep(TestIds.Submit);
    }

    private static class TestIds
    {
        public const string Password = "password-text-input";
        public const string PasswordSet = "password-set-text-input";
        public const string Code = "code-text-input";
        public const string Submit = "submit-button";
        public const string Error = "error";
    }
}
