using GameOver.Devices.Domain.Pairing;

namespace GameOver.Devices.Application.Pairing;

public interface IUserCodeGenerator
{
    UserCode Generate();
}
