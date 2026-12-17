using System.Security.Cryptography;
using GameOver.Devices.Application.Pairing;
using GameOver.Devices.Domain.Pairing;

namespace GameOver.Devices.Infrastructure.Pairing;

internal sealed class RandomUserCodeGenerator : IUserCodeGenerator
{
    public UserCode Generate() => UserCode.From(RandomNumberGenerator.GetString(UserCode.Alphabet, UserCode.Length));
}
