using System.Diagnostics;

namespace GameOver.BuildingBlocks.Infrastructure.Logging;

public static class ExceptionLogging
{
    // For logs that must not carry personal data: never the exception object or its message.
    extension(Exception exception)
    {
        public string TypeName => exception.GetType().FullName ?? exception.GetType().Name;

        public string StackFramesWithoutFiles => new StackTrace(exception, false).ToString();
    }
}
