using Microsoft.EntityFrameworkCore;
using NanoidDotNet;
using SaveItForPantry.Data;

namespace SaveItForPantry.Services
{
    public class LocationService
    {
        private readonly ApplicationDbContext _db;

        public LocationService(ApplicationDbContext db)
        {
            _db = db;
        }

        public async Task<List<Location>> GetLocationsAsync()
        {
            return await _db.Locations
                .Include(l => l.LocationItems)
                .ThenInclude(li => li.ItemData)
                .ToListAsync();
        }

        public async Task<Location?> GetLocationByIdAsync(int id)
        {
            return await _db.Locations
                .Include(l => l.LocationItems)
                .ThenInclude(li => li.ItemData)
                .FirstOrDefaultAsync(l => l.Id == id);
        }

        public async Task<Location> CreateLocationAsync(Location location)
        {
            _db.Locations.Add(location);
            await _db.SaveChangesAsync();
            return location;
        }

        public async Task AddItemToLocationAsync(int locationId, int itemDataId, int quantity, DateTime? expirationDate)
        {
            if (quantity <= 0)
            {
                throw new InvalidOperationException("Quantity must be at least 1.");
            }

            var locationExists = await _db.Locations.AnyAsync(l => l.Id == locationId);
            var itemExists = await _db.ItemData.AnyAsync(i => i.Id == itemDataId);
            if (!locationExists || !itemExists)
            {
                throw new InvalidOperationException("That location or product no longer exists.");
            }

            var expiration = NormalizeExpiration(expirationDate);
            var existingItems = await _db.LocationItems
                .Where(li => li.LocationId == locationId && li.ItemDataId == itemDataId)
                .ToListAsync();

            var locationItem = existingItems.FirstOrDefault(li => SameExpiration(li.ExpirationDate, expiration));
            if (locationItem != null)
            {
                locationItem.Quantity += quantity;
                locationItem.ExpirationDate = expiration;
            }
            else
            {
                locationItem = new LocationItem
                {
                    LocationId = locationId,
                    ItemDataId = itemDataId,
                    Quantity = quantity,
                    ExpirationDate = expiration,
                    ShortId = await GenerateUniqueShortIdAsync()
                };
                _db.LocationItems.Add(locationItem);
            }

            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                var entry = _db.Entry(locationItem);
                if (entry.State == EntityState.Added)
                {
                    entry.State = EntityState.Detached;
                }
                else
                {
                    await entry.ReloadAsync();
                }

                throw;
            }
        }

        public async Task UpdateLocationAsync(Location location)
        {
            var tracked = await _db.Locations.FirstOrDefaultAsync(l => l.Id == location.Id);
            if (tracked is null)
            {
                return;
            }

            tracked.Name = location.Name.Trim();
            await _db.SaveChangesAsync();
        }

        public async Task DeleteLocationAsync(int locationId)
        {
            var location = await _db.Locations
                .Include(l => l.LocationItems)
                .FirstOrDefaultAsync(l => l.Id == locationId);
            if (location != null)
            {
                _db.LocationItems.RemoveRange(location.LocationItems);
                _db.Locations.Remove(location);
                await _db.SaveChangesAsync();
            }
        }

        /// <summary>
        /// Returns true when this row was combined with another batch of the same product and expiration date.
        /// </summary>
        public async Task<bool> UpdateLocationItemAsync(LocationItem locationItem)
        {
            var tracked = await _db.LocationItems.FirstOrDefaultAsync(li => li.Id == locationItem.Id);
            if (tracked is null)
            {
                return false;
            }

            var expiration = NormalizeExpiration(locationItem.ExpirationDate);
            var siblings = await _db.LocationItems
                .Where(li => li.Id != tracked.Id && li.LocationId == tracked.LocationId && li.ItemDataId == tracked.ItemDataId)
                .ToListAsync();
            var matches = siblings.Where(li => SameExpiration(li.ExpirationDate, expiration)).ToList();

            tracked.Quantity = locationItem.Quantity + matches.Sum(match => match.Quantity);
            tracked.ExpirationDate = expiration;
            if (matches.Count > 0)
            {
                _db.LocationItems.RemoveRange(matches);
            }

            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                foreach (var match in matches)
                {
                    var siblingEntry = _db.Entry(match);
                    if (siblingEntry.State == EntityState.Deleted)
                    {
                        siblingEntry.State = EntityState.Unchanged;
                    }
                }

                await _db.Entry(tracked).ReloadAsync();
                throw;
            }

            return matches.Count > 0;
        }

        public async Task<List<LocationItem>> GetItemsForProductAsync(int itemDataId)
        {
            return await _db.LocationItems
                .AsNoTracking()
                .Include(li => li.Location)
                .Where(li => li.ItemDataId == itemDataId)
                .OrderBy(li => li.ExpirationDate)
                .ToListAsync();
        }

        public async Task DecrementItemQuantityAsync(int locationItemId)
        {
            var locationItem = await _db.LocationItems.FindAsync(locationItemId);
            if (locationItem == null)
            {
                return;
            }

            if (locationItem.Quantity > 1)
            {
                locationItem.Quantity--;
                await _db.SaveChangesAsync();
            }
            else
            {
                _db.LocationItems.Remove(locationItem);
                await _db.SaveChangesAsync();
            }
        }

        public async Task RemoveUpcFromLocationAsync(int locationItemId)
        {
            var locationItem = await _db.LocationItems.FindAsync(locationItemId);
            if (locationItem != null)
            {
                _db.LocationItems.Remove(locationItem);
                await _db.SaveChangesAsync();
            }
        }

        private async Task<string> GenerateUniqueShortIdAsync()
        {
            for (var attempt = 0; attempt < 5; attempt++)
            {
                var shortId = Nanoid.Generate(Nanoid.Alphabets.NoLookAlikes, 4);
                var exists = await _db.LocationItems.AnyAsync(li => li.ShortId == shortId);
                if (!exists)
                {
                    return shortId;
                }
            }

            return Nanoid.Generate(Nanoid.Alphabets.NoLookAlikes, 8);
        }

        private static DateTime? NormalizeExpiration(DateTime? expirationDate) => expirationDate?.Date;

        private static bool SameExpiration(DateTime? left, DateTime? right) =>
            NormalizeExpiration(left) == NormalizeExpiration(right);
    }
}
