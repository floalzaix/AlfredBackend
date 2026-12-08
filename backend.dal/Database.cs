/**
 * The goal of this class is to register the Models that you
 * want to persist (save to the db).
 *
 * It will be instantiated by the DI (Dependency Injection) of this
 * project (Backend.DAL) using this syntax:
 * build.Services.AddDbContext<AppDbContext>(...)
 * It basically says that when asked an AppDbContext, it should
 * give the DbContext inherited class (AppDbContext) instantiated
 * with the given options and all the models.
 *
 * The second purpose of registering the models here is that the
 * migration process checks the listed models and creates them in the
 * database once updated.
 *
 * There is also a part for the constraints as you can for instance
 * have a foreign on an Entity that you want to find back in the db.
 *
 * Meant to be used only in the repositories.
 */

//
//  Imports
//

using Backend.Models;

using Microsoft.EntityFrameworkCore;

namespace Backend.DAL;

//
//  Class
//

public class AppDbContext(
    DbContextOptions<AppDbContext> options
) : DbContext(options)
{
    //
    //  Entities registry
    //

    // public DbSet<MyExampleModel> MyExampleModels => Set<MyExampleModel>();
    public DbSet<User> Users => Set<User>();
    public DbSet<UserToken> UserTokens => Set<UserToken>();
    public DbSet<Household> Households => Set<Household>();
    public DbSet<HouseholdMember> HouseholdMembers => Set<HouseholdMember>();
    public DbSet<Room> Rooms => Set<Room>();
    public DbSet<CompatibleDevice> CompatibleDevices => Set<CompatibleDevice>();
    public DbSet<Device> Devices => Set<Device>();
    public DbSet<SensorReading> SensorReadings => Set<SensorReading>();

    // YOURS

    //
    //  Constraints registry
    //

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<SensorReading>(reading =>
        {
            reading.Property(r => r.Key).HasMaxLength(100).IsRequired();
            reading.Property(r => r.Value).HasMaxLength(500).IsRequired();
            reading.Property(r => r.Unit).HasMaxLength(32);
            reading.HasIndex(r => new { r.DeviceId, r.MeasuredAt, r.Key });
            reading.HasOne<Device>().WithMany().HasForeignKey(r => r.DeviceId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // modelBuilder.Entity<MyExampleModel>(model => {
        //     model.HasOne(model => model.myExampleCategory)
        //         .WithMany(category => category.myExampleModel)
        //         .HasForeignKey(model => model.myExampleCategoryId)
        //         .OnDelete(DeleteBehavior.Restrict); <- Could be DeleteBehavior.Cascade too
        // });

        modelBuilder.Entity<User>(user =>
        {
            user.HasIndex(u => u.Email).IsUnique();
            user.Property(u => u.Username).HasMaxLength(64);
            user.Property(u => u.Email).HasMaxLength(256);
            user.Property(u => u.PasswordHash).HasMaxLength(512);
            user.Property(u => u.Role).HasMaxLength(32);
        });

        modelBuilder.Entity<UserToken>(userToken =>
        {
            userToken.HasOne<User>()
                .WithMany()
                .HasForeignKey(ut => ut.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            userToken.HasIndex(ut => ut.Jti).IsUnique();
            userToken.HasIndex(ut => ut.ExpiresAt);
        });

        modelBuilder.Entity<Household>(household =>
        {
            household.Property(h => h.Name).HasMaxLength(100).IsRequired();
            household.Property(h => h.InvitationCode).HasMaxLength(16);
            household.HasIndex(h => h.InvitationCode).IsUnique();
        });

        modelBuilder.Entity<HouseholdMember>(member =>
        {
            member.HasKey(m => new { m.HouseholdId, m.UserId });
            member.Property(m => m.Role)
                .HasConversion<string>()
                .HasMaxLength(16)
                .IsRequired();
            member.HasOne<Household>()
                .WithMany()
                .HasForeignKey(m => m.HouseholdId)
                .OnDelete(DeleteBehavior.Cascade);
            member.HasOne<User>()
                .WithMany()
                .HasForeignKey(m => m.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Room>(room =>
        {
            room.Property(r => r.Name).HasMaxLength(100).IsRequired();
            room.HasOne<Household>()
                .WithMany()
                .HasForeignKey(r => r.HouseholdId)
                .OnDelete(DeleteBehavior.Cascade);
            // One room name per household.
            room.HasIndex(r => new { r.HouseholdId, r.Name }).IsUnique();
        });

        modelBuilder.Entity<CompatibleDevice>(model =>
        {
            model.Property(m => m.Name).HasMaxLength(100).IsRequired();
            model.Property(m => m.Manufacturer).HasMaxLength(100).IsRequired();
            model.Property(m => m.Type)
                .HasConversion<string>()
                .HasMaxLength(16)
                .IsRequired();
            model.Property(m => m.Protocol)
                .HasConversion<string>()
                .HasMaxLength(16)
                .IsRequired();

            // APP-01: starting catalog, managed later by SUP-01.
            model.HasData(CompatibleDeviceCatalog);
        });

        modelBuilder.Entity<Device>(device =>
        {
            device.Property(d => d.Name).HasMaxLength(100).IsRequired();
            device.Property(d => d.Description).HasMaxLength(500);
            device.HasOne<Household>()
                .WithMany()
                .HasForeignKey(d => d.HouseholdId)
                .OnDelete(DeleteBehavior.Cascade);
            // PIE-05: deleting a room keeps its devices in the
            // household, without a room.
            device.HasOne<Room>()
                .WithMany()
                .HasForeignKey(d => d.RoomId)
                .OnDelete(DeleteBehavior.SetNull);
            // A catalog entry used by a device cannot be removed
            // (SUP-01 deactivates it instead).
            device.HasOne<CompatibleDevice>()
                .WithMany()
                .HasForeignKey(d => d.CompatibleDeviceId)
                .OnDelete(DeleteBehavior.Restrict);
            // One device name per household.
            device.HasIndex(d => new { d.HouseholdId, d.Name }).IsUnique();
        });
    }

    //
    //  Seed data
    //

    // Fixed ids so the migration stays stable.
    private static readonly CompatibleDevice[] CompatibleDeviceCatalog =
    [
        new() { Id = new Guid("8f1f5c2e-0001-4a6b-9c1d-000000000001"), Name = "Ampoule connectée blanche", Manufacturer = "Lumina", Type = DeviceType.Light, Protocol = DeviceProtocol.Zigbee, IsActive = true },
        new() { Id = new Guid("8f1f5c2e-0001-4a6b-9c1d-000000000002"), Name = "Ampoule couleur RGB", Manufacturer = "Lumina", Type = DeviceType.Light, Protocol = DeviceProtocol.Wifi, SupportsColor = true, IsActive = true },
        new() { Id = new Guid("8f1f5c2e-0001-4a6b-9c1d-000000000003"), Name = "Volet roulant motorisé", Manufacturer = "Volta", Type = DeviceType.Shutter, Protocol = DeviceProtocol.ZWave, IsActive = true },
        new() { Id = new Guid("8f1f5c2e-0001-4a6b-9c1d-000000000004"), Name = "Capteur température et humidité", Manufacturer = "Sensia", Type = DeviceType.Sensor, Protocol = DeviceProtocol.Zigbee, IsActive = true },
        new() { Id = new Guid("8f1f5c2e-0001-4a6b-9c1d-000000000005"), Name = "Sonde extérieure température et humidité", Manufacturer = "Sensia", Type = DeviceType.Sensor, Protocol = DeviceProtocol.Matter, IsActive = true },
        new() { Id = new Guid("8f1f5c2e-0001-4a6b-9c1d-000000000006"), Name = "Prise connectée avec mesure", Manufacturer = "Plugo", Type = DeviceType.Plug, Protocol = DeviceProtocol.Mqtt, IsActive = true },
        new() { Id = new Guid("8f1f5c2e-0001-4a6b-9c1d-000000000007"), Name = "Thermostat intelligent", Manufacturer = "Calora", Type = DeviceType.Thermostat, Protocol = DeviceProtocol.Matter, IsActive = true },
    ];
}
