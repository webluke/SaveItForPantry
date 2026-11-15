using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SaveItForPantry.Data;

namespace SaveItForPantry.Services
{
    public sealed record HouseholdMember(string Id, string Email, bool IsAdmin);

    public class HouseholdUserService
    {
        public const string RegistrationClosedMessage = "Registration is closed. Ask a household admin to add your account.";

        private readonly ApplicationDbContext _db;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly ILogger<HouseholdUserService> _logger;

        public HouseholdUserService(
            ApplicationDbContext db,
            UserManager<ApplicationUser> userManager,
            RoleManager<IdentityRole> roleManager,
            ILogger<HouseholdUserService> logger)
        {
            _db = db;
            _userManager = userManager;
            _roleManager = roleManager;
            _logger = logger;
        }

        public async Task<bool> IsRegistrationOpenAsync()
            => !await _db.Users.AnyAsync();

        public Task<IdentityResult> RegisterFirstUserAsync(ApplicationUser user, string password)
            => CreateUserAsync(user, password, makeAdmin: true, onlyIfHouseholdEmpty: true, login: null);

        public Task<IdentityResult> RegisterFirstExternalUserAsync(ApplicationUser user, UserLoginInfo login)
            => CreateUserAsync(user, password: null, makeAdmin: true, onlyIfHouseholdEmpty: true, login: login);

        public Task<IdentityResult> AddMemberAsync(string email, string password, bool makeAdmin)
        {
            var user = new ApplicationUser
            {
                UserName = email,
                Email = email
            };

            return CreateUserAsync(user, password, makeAdmin, onlyIfHouseholdEmpty: false, login: null);
        }

        public async Task<IReadOnlyList<HouseholdMember>> ListMembersAsync()
        {
            await EnsureAdminRoleAsync();
            var adminIds = (await _userManager.GetUsersInRoleAsync(AppRoles.Admin))
                .Select(user => user.Id)
                .ToHashSet(StringComparer.Ordinal);

            var users = await _userManager.Users.OrderBy(user => user.Email).ToListAsync();
            return users
                .Select(user => new HouseholdMember(
                    user.Id,
                    user.Email ?? user.UserName ?? user.Id,
                    adminIds.Contains(user.Id)))
                .ToList();
        }

        public async Task<IdentityResult> RemoveMemberAsync(string userId, string actingUserId)
        {
            if (string.Equals(userId, actingUserId, StringComparison.Ordinal))
                return Failed("You can't remove your own account here.");

            var user = await _userManager.FindByIdAsync(userId);
            if (user is null)
                return Failed("That account was not found.");

            if (await _userManager.IsInRoleAsync(user, AppRoles.Admin) && await CountAdminsAsync() <= 1)
                return Failed("Keep at least one person who can add household members.");

            return await _userManager.DeleteAsync(user);
        }

        public async Task<IdentityResult> SetAdminAsync(string userId, bool makeAdmin)
        {
            await EnsureAdminRoleAsync();
            var user = await _userManager.FindByIdAsync(userId);
            if (user is null)
                return Failed("That account was not found.");

            var isAdmin = await _userManager.IsInRoleAsync(user, AppRoles.Admin);
            if (makeAdmin)
            {
                if (isAdmin)
                    return IdentityResult.Success;

                return await _userManager.AddToRoleAsync(user, AppRoles.Admin);
            }

            if (!isAdmin)
                return IdentityResult.Success;

            if (await CountAdminsAsync() <= 1)
                return Failed("Keep at least one person who can add household members.");

            return await _userManager.RemoveFromRoleAsync(user, AppRoles.Admin);
        }

        /// <summary>
        /// The first person to sign in when nobody can add users yet becomes the admin.
        /// Returns true when this call granted that role.
        /// </summary>
        public async Task<bool> ClaimAdminIfNoneAsync(ApplicationUser user)
        {
            await EnsureAdminRoleAsync();
            if (await _userManager.IsInRoleAsync(user, AppRoles.Admin))
                return false;

            if (await CountAdminsAsync() > 0)
                return false;

            if (!user.IsApproved)
            {
                user.IsApproved = true;
                var update = await _userManager.UpdateAsync(user);
                if (!update.Succeeded)
                    return false;
            }

            var result = await _userManager.AddToRoleAsync(user, AppRoles.Admin);
            if (!result.Succeeded)
                return false;

            _logger.LogInformation("Granted household admin to {Email} because nobody could add users yet.", user.Email);
            return true;
        }

        private async Task<IdentityResult> CreateUserAsync(
            ApplicationUser user,
            string? password,
            bool makeAdmin,
            bool onlyIfHouseholdEmpty,
            UserLoginInfo? login)
        {
            await using var transaction = await _db.Database.BeginTransactionAsync();
            try
            {
                if (onlyIfHouseholdEmpty && await _db.Users.AnyAsync())
                {
                    await transaction.RollbackAsync();
                    return Failed(RegistrationClosedMessage);
                }

                user.IsApproved = true;
                user.EmailConfirmed = true;
                await EnsureAdminRoleAsync();

                var result = password is null
                    ? await _userManager.CreateAsync(user)
                    : await _userManager.CreateAsync(user, password);
                if (!result.Succeeded)
                {
                    await transaction.RollbackAsync();
                    return result;
                }

                if (login is not null)
                {
                    result = await _userManager.AddLoginAsync(user, login);
                    if (!result.Succeeded)
                    {
                        await transaction.RollbackAsync();
                        return result;
                    }
                }

                if (makeAdmin)
                {
                    result = await _userManager.AddToRoleAsync(user, AppRoles.Admin);
                    if (!result.Succeeded)
                    {
                        await transaction.RollbackAsync();
                        return result;
                    }
                }

                await transaction.CommitAsync();
                return result;
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        private async Task EnsureAdminRoleAsync()
        {
            if (await _roleManager.RoleExistsAsync(AppRoles.Admin))
                return;

            var result = await _roleManager.CreateAsync(new IdentityRole(AppRoles.Admin));
            if (!result.Succeeded && result.Errors.All(error => error.Code != "DuplicateRoleName"))
            {
                throw new InvalidOperationException(
                    $"Could not create the {AppRoles.Admin} role: {string.Join(", ", result.Errors.Select(error => error.Description))}");
            }
        }

        private async Task<int> CountAdminsAsync()
            => (await _userManager.GetUsersInRoleAsync(AppRoles.Admin)).Count;

        private static IdentityResult Failed(string description)
            => IdentityResult.Failed(new IdentityError { Description = description });
    }
}
