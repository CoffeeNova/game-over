using System.ComponentModel.DataAnnotations;

namespace GameOver.Host.Configuration;

internal sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    [Required(ErrorMessage = "Environment variable Database__ConnectionString is required.")]
    public string ConnectionString { get; init; } = string.Empty;
}
