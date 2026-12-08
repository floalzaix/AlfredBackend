/**
 * Repository rules for member roles and invitation codes.
 */

using Backend.DAL;
using Backend.DAL.Repositories;
using Backend.Models;
using Backend.Models.Exceptions;

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Backend.Tests.Integration;

public class HouseholdManagementTests
{
    [Fact]
    public async Task MemberManagementAndInvitationRulesAreEnforced()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();

        var household = Guid.NewGuid();
        var admin = Guid.NewGuid();
        var member = Guid.NewGuid();
        var newcomer = Guid.NewGuid();

        foreach (var id in new[] { admin, member, newcomer })
        {
            db.Users.Add(new User
            {
                Id = id,
                Username = id.ToString(),
                Email = $"{id}@example.com",
                PasswordHash = "hash",
                Role = "User",
            });
        }

        db.Households.Add(new Household
        {
            Id = household,
            Name = "Test",
            InvitationCode = "ABCDEFGH23456789",
            InvitationCodeExpiresAt = DateTime.UtcNow.AddHours(1),
        });
        db.HouseholdMembers.AddRange(
            new HouseholdMember
            {
                HouseholdId = household,
                UserId = admin,
                Role = HouseholdRole.Admin,
            },
            new HouseholdMember
            {
                HouseholdId = household,
                UserId = member,
                Role = HouseholdRole.Member,
            });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var repository = new HouseholdRepository(db);

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            repository.ChangeMemberRoleAsync(
                household, member, member, HouseholdRole.Admin));
        await Assert.ThrowsAsync<ForbiddenException>(() =>
            repository.RemoveMemberAsync(household, member, admin));
        await Assert.ThrowsAsync<ForbiddenException>(() =>
            repository.ReplaceInvitationCodeAsync(household, member, null));

        await Assert.ThrowsAsync<ConflictException>(() =>
            repository.ChangeMemberRoleAsync(
                household, admin, admin, HouseholdRole.Member));
        await Assert.ThrowsAsync<ConflictException>(() =>
            repository.RemoveMemberAsync(household, admin, admin));

        await repository.ChangeMemberRoleAsync(
            household, admin, member, HouseholdRole.Admin);
        await repository.ChangeMemberRoleAsync(
            household, member, admin, HouseholdRole.Member);
        await repository.RemoveMemberAsync(household, member, admin);

        await repository.ReplaceInvitationCodeAsync(
            household, member, "JKLMNPQR23456789");
        Assert.Null(await repository.AddMemberByCodeAsync(
            "ABCDEFGH23456789", newcomer));
        Assert.Equal(
            household,
            await repository.AddMemberByCodeAsync("JKLMNPQR23456789", newcomer));

        await repository.ReplaceInvitationCodeAsync(household, member, null);
        Assert.Null(await repository.AddMemberByCodeAsync(
            "JKLMNPQR23456789", admin));
    }
}
