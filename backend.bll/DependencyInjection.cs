/**
 * Depency injection file.
 * 
 * It is declared in Program.cs as a Scope.
 * 
 * Here every interface that you add thanks to the method
 * AddScoped will be injected with the requested class.
 * 
 * It meants, that for instance if you have a service and that a certain  
 * controller or else needs it (meaning that the service is in its class        
 * constructor args), if you ask for a certain IService in the constructot  
 * (interface of the required service) then when the service will be     
 * asked in a controller or else then a Service respecting the IService       
 * contract will be created and injected in the controller or else. Therefore, no  
 * need to pass the service arg to the controller or else when creating it.
 * 
 * The goals of dependency injection are:
 *   - To provide objects with their dependencies instead of having
 *     them create those dependencies themselves.
 *   - To reduce coupling to concrete implementations, making
 *     dependencies easier to replace and code easier to test.
 *
 * Using a dependency injection also allows us:
 *   - To centralise dependency registration and manage instance
 *     lifetimes, such as singleton, scoped, and transient.
 *   - To automatically construct dependency graphs, avoiding
 *     repetitive manual object creation and wiring.
 */

using Backend.BLL.Interfaces;
using Backend.BLL.Services;
using Backend.DAL;
using Backend.DAL.Interfaces;
using Backend.Models;

using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backend.BLL;

//
//  Class
//

public static class DependencyInjection
{

    public static IServiceCollection AddBLL(this IServiceCollection services)
    {
        services.AddDAL();

        // Adding the JWT configuration file to the app
        services.AddOptions<JwtConfig>()
            .BindConfiguration("JwtConfig")
            .ValidateDataAnnotations()
            .ValidateOnStart();

        // services.AddScoped<Interface, Class(implementating the interface)>();
        // ex : services.AddScoped<IService, Service>();
        // 
        // Here the Service class should implement the IService interface, and if
        // a controller or else needs the service, then it will be automatically given to
        // it no need to pass it.
        //
        // The purpose here is to have the cleanest objects possible -> Every time that
        // you need a service or any other objects then it has the fewest args to be
        // passed to it, just the logic ones, like the n_iteration or stuff like that.  

        //
        //  Services registry
        //

        services.AddScoped<IExampleService, ExampleService>();
        services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IRoomService, RoomService>();
        services.AddScoped<IHouseholdService, HouseholdService>();
        services.AddScoped<IDeviceService, DeviceService>();
        services.AddScoped<IRoutineService, RoutineService>();
        services.AddScoped<ISceneService, SceneService>();
        services.AddScoped<ISupervisionLogger, SupervisionLogger>();
        services.AddScoped<INotificationService, NotificationService>();
        services.AddScoped<IAdminService, AdminService>();

        // ROU-04 / ROU-07: schedule time zone and scheduler rhythm.
        services.AddOptions<RoutineConfig>()
            .BindConfiguration("RoutineConfig")
            .ValidateDataAnnotations()
            .ValidateOnStart();

        // APP-04: protocol drivers, tried in this order. Real drivers
        // come first; the simulated one answers for everything else.
        services.AddOptions<MqttConfig>()
            .BindConfiguration("MqttConfig")
            .ValidateDataAnnotations()
            .ValidateOnStart();

        // APP-07: one instance is both a driver and the hosted service
        // that keeps the broker connection (no-op when disabled).
        services.AddSingleton<MqttDeviceProtocol>();
        services.AddSingleton<IDeviceProtocol>(
            sp => sp.GetRequiredService<MqttDeviceProtocol>());
        services.AddHostedService(
            sp => sp.GetRequiredService<MqttDeviceProtocol>());

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IDeviceProtocol, SimulatedDeviceProtocol>();

        return services;
    }
}
