namespace GameOver.Shared.Policy.Days;

// Does not implement IError: that marker lives in a server project, and shared projects reference only shared projects.
public sealed record UnknownTimeZoneError(string TimeZoneId);
