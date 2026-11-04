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
                return;
            }

            var locationExists = await _db.Locations.AnyAsync(l => l.Id == locationId);
            var itemExists = await _db.ItemData.AnyAsync(i => i.Id == itemDataId);
            if (!locationExists || !itemExists)
            {
                return;
            }

            var locationItem = await _db.LocationItems.FirstOrDefaultAsync(li =>
                li.LocationId == locationId &&
                li.ItemDataId == itemDataId &&
                li.ExpirationDate == expirationDate);

            if (locationItem != null)
            {
                locationItem.Quantity += quantity;
            }
            else
            {
                locationItem = new LocationItem
                {
                    LocationId = locationId,
                    ItemDataId = itemDataId,
                    Quantity = quantity,
                    ExpirationDate = expirationDate,
                    ShortId = GenerateShortId()
                };
                _db.LocationItems.Add(locationItem);
            }

            await _db.SaveChangesAsync();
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

        public async Task UpdateLocationItemAsync(LocationItem locationItem)
        {
            var tracked = await _db.LocationItems.FirstOrDefaultAsync(li => li.Id == locationItem.Id);
            if (tracked is null)
            {
                return;
            }

            tracked.Quantity = locationItem.Quantity;
            tracked.ExpirationDate = locationItem.ExpirationDate;
            await _db.SaveChangesAsync();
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

        private static string GenerateShortId()
        {
            return Nanoid.Generate(Nanoid.Alphabets.NoLookAlikes, 4);
        }
    }
}
