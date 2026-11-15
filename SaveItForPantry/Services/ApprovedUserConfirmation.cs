using Microsoft.AspNetCore.Identity;
using SaveItForPantry.Data;

namespace SaveItForPantry.Services
{
    /// <summary>
    /// Blocks sign-in until <see cref="ApplicationUser.IsApproved"/> is set.
    /// </summary>
    public sealed class ApprovedUserConfirmation : IUserConfirmation<ApplicationUser>
    {
        public Task<bool> IsConfirmedAsync(UserManager<ApplicationUser> manager, ApplicationUser user)
            => Task.FromResult(user.IsApproved);
    }
}
