using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace SaveItForPantry.Data
{
    public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : IdentityDbContext<ApplicationUser>(options)
    {
        public DbSet<ItemData> ItemData { get; set; } = null!;
        public DbSet<Location> Locations { get; set; } = null!;
        public DbSet<LocationItem> LocationItems { get; set; } = null!;
        public DbSet<ShoppingList> ShoppingLists { get; set; } = null!;
        public DbSet<ShoppingListItem> ShoppingListItems { get; set; } = null!;

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);

            builder.Entity<ItemData>(entity =>
            {
                entity.Property(x => x.Upc).HasMaxLength(64);
                entity.HasIndex(x => x.Upc).IsUnique();
            });
        }
    }
}
