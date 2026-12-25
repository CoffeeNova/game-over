namespace GameOver.Web.Host.ErrorHandling;

internal static class ProblemResponses
{
    extension(IProblemDetailsService problemDetails)
    {
        // An Accept header without JSON makes the writer decline; the response is then the status without a body.
        public async Task WriteStatus(HttpContext context, int statusCode)
        {
            context.Response.StatusCode = statusCode;
            await problemDetails.TryWriteAsync(
                new ProblemDetailsContext { HttpContext = context, ProblemDetails = { Status = statusCode } }
            );
        }
    }
}
