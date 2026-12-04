using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Antiforgery;

namespace OpenIddictSpike.Server;

/// <summary>Bare server-rendered pages. The product renders these with themed Razor pages (E02-F02-S01).</summary>
public static class HtmlPages
{
    public static IResult Login(AntiforgeryTokenSet tokens, string returnUrl, bool failed) =>
        Page(
            "Sign in",
            $"""
            {(failed ? "<p role=\"alert\">Wrong email or password.</p>" : "")}
            <form method="post" action="/account/login">
              {Antiforgery(tokens)}
              <input type="hidden" name="returnUrl" value="{Encode(returnUrl)}">
              <label>Email <input name="email" type="email" autocomplete="username" required></label>
              <label>Password <input name="password" type="password" autocomplete="current-password" required></label>
              <button type="submit">Sign in</button>
            </form>
            """
        );

    public static IResult Verify(AntiforgeryTokenSet tokens, string userCode, string? error) =>
        Page(
            "Pair a device",
            $"""
            {(error is null ? "" : $"<p role=\"alert\">{Encode(error)}</p>")}
            <p>Enter the code shown on the child's PC to add it to your family.</p>
            <form method="post" action="/connect/verify">
              {Antiforgery(tokens)}
              <label>Code <input name="user_code" value="{Encode(userCode)}" autocomplete="off" required></label>
              <button type="submit">Pair device</button>
            </form>
            """
        );

    public static IResult Message(string title, string text) => Page(title, $"<p>{Encode(text)}</p>");

    private static string Antiforgery(AntiforgeryTokenSet tokens) =>
        $"<input type=\"hidden\" name=\"{Encode(tokens.FormFieldName)}\" value=\"{Encode(tokens.RequestToken ?? "")}\">";

    private static string Encode(string value) => HtmlEncoder.Default.Encode(value);

    private static IResult Page(string title, string body) =>
        Results.Content(
            $"""
            <!DOCTYPE html>
            <html lang="en">
            <head><meta charset="utf-8"><title>{Encode(title)}</title></head>
            <body><h1>{Encode(title)}</h1>{body}</body>
            </html>
            """,
            "text/html; charset=utf-8"
        );
}
