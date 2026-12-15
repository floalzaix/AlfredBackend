/**
 * EVO-03: programs of the household appliances and the fridge target
 * range. Shared by the validation (DeviceCapabilities), the simulated
 * driver and the API, so a routine can only start a program that the
 * appliance offers.
 */

//
//  Imports
//

using Backend.Models;

namespace Backend.BLL.Services;

//
//  Class
//

public static class ApplianceCatalog
{
    //
    //  Properties
    //

    public const double FridgeMinTarget = 1;
    public const double FridgeMaxTarget = 8;

    private static readonly ApplianceProgram[] WashingPrograms =
    [
        new("Coton 40°", 120),
        new("Synthétiques", 90),
        new("Délicat", 60),
        new("Rapide 15'", 15)
    ];

    private static readonly ApplianceProgram[] DishwasherPrograms =
    [
        new("Eco", 180),
        new("Intensif 70°", 130),
        new("Auto", 100),
        new("Rapide 45°", 30)
    ];

    //
    //  Methods
    //

    public static bool HasCycle(DeviceType type) =>
        type is DeviceType.WashingMachine or DeviceType.Dishwasher;

    public static IReadOnlyList<ApplianceProgram> Programs(DeviceType type) => type switch
    {
        DeviceType.WashingMachine => WashingPrograms,
        DeviceType.Dishwasher => DishwasherPrograms,
        _ => []
    };

    // Case-insensitive, so "eco" and "Eco" are the same program.
    public static ApplianceProgram? FindProgram(DeviceType type, string? name) =>
        Programs(type).FirstOrDefault(program =>
            string.Equals(program.Name, name?.Trim(), StringComparison.OrdinalIgnoreCase));
}
