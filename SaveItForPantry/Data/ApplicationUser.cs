using Microsoft.AspNetCore.Identity;

namespace SaveItForPantry.Data
{
    // Add profile data for application users by adding properties to the ApplicationUser class
    public class ApplicationUser : IdentityUser
    {
        /// <summary>
        /// Household members can sign in only after they are approved.
        /// The first account is approved automatically. Later accounts are approved when an admin adds them.
        /// </summary>
        public bool IsApproved { get; set; }
    }

}
