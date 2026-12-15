/** TEC-05: explicit allowlist; never export credentials, tokens or other members. */
namespace Backend.Models;

public sealed record PersonalDataProfile(Guid Id, string Username, string Email, string Role, bool IsSuspended);
public sealed record PersonalDataHousehold(Guid Id, string Name, DateTime CreatedAt, string Role, DateTime JoinedAt);
public sealed record PersonalDataExport(DateTime ExportedAt, PersonalDataProfile Profile, IReadOnlyList<PersonalDataHousehold> Households);
