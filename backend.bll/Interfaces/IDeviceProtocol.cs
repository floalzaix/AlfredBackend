/**
 * Protocol layer of the devices (APP-04).
 *
 * The rest of the app only talks to this interface, so it cannot
 * tell a simulated device from a real one. Each implementation says
 * which protocols it handles; DeviceService picks the first match in
 * registration order. APP-07 adds a real driver (e.g. MQTT) before
 * the simulated one, without changing anything else.
 */

//
//  Imports
//

using Backend.Models;

namespace Backend.BLL.Interfaces;

//
//  Interface
//

public interface IDeviceProtocol
{
    bool Supports(DeviceProtocol protocol);

    // Pairing when the device is connected to a household (APP-02).
    Task<DeviceState> ConnectAsync(
        Device device,
        CompatibleDevice model,
        CancellationToken cancellationToken = default);

    // Online / offline status and current values (APP-03).
    Task<DeviceState> GetStateAsync(
        Device device,
        CompatibleDevice model,
        CancellationToken cancellationToken = default);

    // Apply a command and return the new state (CTL-01 to CTL-03).
    // Called only for online devices and supported commands.
    Task<DeviceState> SendCommandAsync(
        Device device,
        CompatibleDevice model,
        DeviceCommand command,
        CancellationToken cancellationToken = default);

    // Forget the device when it leaves the household (APP-06).
    Task DisconnectAsync(
        Device device,
        CancellationToken cancellationToken = default);
}
