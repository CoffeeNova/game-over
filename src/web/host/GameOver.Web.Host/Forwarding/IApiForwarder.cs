namespace GameOver.Web.Host.Forwarding;

internal interface IApiForwarder
{
    Task Forward(HttpContext context);
}
