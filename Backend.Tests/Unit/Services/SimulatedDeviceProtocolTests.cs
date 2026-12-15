/**
 * Unit tests for SimulatedDeviceProtocol (APP-04, CTL-01 to CTL-03).
 *
 * A simulated device must behave like a real one: commands change
 * its state and the next read shows it.
 */

//
//  Imports
//

namespace Backend.Tests.Unit.Services;

using Backend.BLL.Services;
using Backend.Models;

//
//  Class
//

public class SimulatedDeviceProtocolTests
{
    //
    //  Properties
    //

    private readonly SimulatedDeviceProtocol protocol = new(TimeProvider.System);
    private readonly Device device = new() { Id = Guid.NewGuid(), Name = "Lampe" };

    //
    //  Methods
    //

    [Fact]
    public async Task PowerAndBrightness_ShouldBeReadBack()
    {
        var light = new CompatibleDevice { Type = DeviceType.Light };
        await this.protocol.ConnectAsync(this.device, light);

        await this.protocol.SendCommandAsync(this.device, light, new DeviceCommand(Power: false));
        DeviceState off = await this.protocol.GetStateAsync(this.device, light);
        Assert.Contains(new DeviceReading("power", "off"), off.Readings);

        // Raising the brightness turns a dimmer back on.
        DeviceState dimmed = await this.protocol.SendCommandAsync(
            this.device, light, new DeviceCommand(Brightness: 30));
        Assert.Contains(new DeviceReading("power", "on"), dimmed.Readings);
        Assert.Contains(new DeviceReading("brightness", "30", "%"), dimmed.Readings);
    }

    [Fact]
    public async Task Color_ShouldOnlyShowOnColorLights()
    {
        var rgb = new CompatibleDevice { Type = DeviceType.Light, SupportsColor = true };
        var white = new CompatibleDevice { Type = DeviceType.Light, SupportsColor = false };

        DeviceState colored = await this.protocol.SendCommandAsync(
            this.device, rgb, new DeviceCommand(Color: "#00ff88"));
        DeviceState plain = await this.protocol.GetStateAsync(
            new Device { Id = Guid.NewGuid() }, white);

        Assert.Contains(new DeviceReading("color", "#00FF88"), colored.Readings);
        Assert.DoesNotContain(plain.Readings, reading => reading.Key == "color");
    }

    [Fact]
    public async Task ShutterPosition_ShouldBeReadBack()
    {
        var shutter = new CompatibleDevice { Type = DeviceType.Shutter };

        DeviceState state = await this.protocol.SendCommandAsync(
            this.device, shutter, new DeviceCommand(Position: 0));

        Assert.Equal([new DeviceReading("position", "0", "%")], state.Readings);
    }
}
