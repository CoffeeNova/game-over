using System.Security.Cryptography;
using GameOver.Devices.Application.Pairing;
using GameOver.Devices.Domain.Pairing;

namespace GameOver.Devices.Infrastructure.Pairing;

internal sealed class RandomUserCodeGenerator : IUserCodeGenerator
{
    public UserCode Generate()
    {
        Span<char> characters = stackalloc char[UserCode.Length];
        for (var index = 0; index < characters.Length; index++)
            characters[index] = UserCode.Alphabet[RandomNumberGenerator.GetInt32(UserCode.Alphabet.Length)];
        return UserCode.From(characters);
    }
}
