namespace GameOver.Shared.Contracts.Devices;

public static class ClientVersionFields
{
    public const int OsVersionMaxLength = 100;
    public const int ClientVersionMaxLength = 50;
    public const string Pattern = "^[0-9A-Za-z .()_+-]+$";
}
