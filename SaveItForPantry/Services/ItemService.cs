using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SaveItForPantry.Data;

namespace SaveItForPantry.Services
{
    public class ItemService
    {
        private readonly IHttpClientFactory _httpFactory;
        private readonly ApplicationDbContext _db;
        private readonly ILogger<ItemService> _logger;
        private readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web) { PropertyNameCaseInsensitive = true };

        public ItemService(IHttpClientFactory httpFactory, ApplicationDbContext db, ILogger<ItemService> logger)
        {
            _httpFactory = httpFactory;
            _db = db;
            _logger = logger;
        }

        public async Task<ItemData?> GetUpcDataByUpcAsync(string upc)
        {
            if (string.IsNullOrWhiteSpace(upc))
            {
                return null;
            }

            upc = upc.Trim();

            var existing = await _db.ItemData.FirstOrDefaultAsync(x => x.Upc == upc);
            if (existing != null)
            {
                return existing;
            }

            try
            {
                var client = _httpFactory.CreateClient("upc");
                var url = $"prod/trial/lookup?upc={Uri.EscapeDataString(upc)}";
                var resp = await client.GetFromJsonAsync<UPCLookUpResponse>(url, _jsonOptions);

                if (resp?.items is null || resp.items.Length == 0)
                {
                    return null;
                }

                var apiItem = resp.items[0];

                var newUpcData = new ItemData
                {
                    Upc = string.IsNullOrWhiteSpace(apiItem.upc) ? upc : apiItem.upc.Trim(),
                    Ean = apiItem.ean,
                    Title = apiItem.title,
                    Description = apiItem.description,
                    Brand = apiItem.brand,
                    Model = apiItem.model,
                    Dimension = apiItem.dimension,
                    Weight = apiItem.weight,
                    Category = apiItem.category,
                    Currency = apiItem.currency,
                    LowestRecordedPrice = apiItem.lowest_recorded_price,
                    HighestRecordedPrice = apiItem.highest_recorded_price,
                    RetrievedAt = DateTime.UtcNow
                };

                if (apiItem.images != null && apiItem.images.Length > 0)
                {
                    newUpcData.ImageUrl = apiItem.images[0];
                }

                if (apiItem.offers != null && apiItem.offers.Length > 0)
                {
                    var offer = apiItem.offers[0];
                    newUpcData.OfferMerchant = offer.merchant;
                    newUpcData.OfferDomain = offer.domain;
                    newUpcData.OfferTitle = offer.title;
                    newUpcData.OfferCurrency = offer.currency;
                    newUpcData.OfferListPrice = offer.list_price;
                    newUpcData.OfferPrice = offer.price;
                    newUpcData.OfferShipping = offer.shipping;
                    newUpcData.OfferCondition = offer.condition;
                    newUpcData.OfferAvailability = offer.availability;
                    newUpcData.OfferLink = offer.link;
                    if (offer.updated_t > 0)
                    {
                        newUpcData.OfferUpdatedT = DateTimeOffset.FromUnixTimeSeconds(offer.updated_t).UtcDateTime;
                    }
                }

                // Another request may have inserted the same UPC while we were calling the API.
                existing = await _db.ItemData.FirstOrDefaultAsync(x => x.Upc == newUpcData.Upc);
                if (existing != null)
                {
                    return existing;
                }

                _db.ItemData.Add(newUpcData);
                await _db.SaveChangesAsync();

                return newUpcData;
            }
            catch (HttpRequestException ex)
            {
                _logger.LogWarning(ex, "UPC API HTTP error for {Upc} (status {StatusCode})", upc, ex.StatusCode);
                return null;
            }
            catch (NotSupportedException ex)
            {
                _logger.LogWarning(ex, "UPC API returned unsupported content for {Upc}", upc);
                return null;
            }
            catch (JsonException ex)
            {
                _logger.LogWarning(ex, "UPC API JSON parse failed for {Upc}", upc);
                return null;
            }
            catch (DbUpdateException ex)
            {
                _logger.LogWarning(ex, "UPC save conflict for {Upc}; reloading local row", upc);
                return await _db.ItemData.FirstOrDefaultAsync(x => x.Upc == upc);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected UPC lookup failure for {Upc}", upc);
                return null;
            }
        }

        public async Task<ItemData?> GetByIdAsync(int id) =>
            await _db.ItemData.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);

        public async Task<ItemData> CreateAsync(ItemData entity)
        {
            entity.Upc = entity.Upc.Trim();
            await EnsureUpcIsUniqueAsync(entity.Upc, excludeId: null);
            _db.ItemData.Add(entity);
            await _db.SaveChangesAsync();
            return entity;
        }

        public async Task UpdateAsync(ItemData entity)
        {
            entity.Upc = entity.Upc.Trim();
            await EnsureUpcIsUniqueAsync(entity.Upc, excludeId: entity.Id);

            var tracked = await _db.ItemData.FirstOrDefaultAsync(x => x.Id == entity.Id)
                ?? throw new InvalidOperationException($"Item {entity.Id} was not found.");

            tracked.Upc = entity.Upc;
            tracked.Ean = entity.Ean;
            tracked.Title = entity.Title;
            tracked.Description = entity.Description;
            tracked.Brand = entity.Brand;
            tracked.Model = entity.Model;
            tracked.Color = entity.Color;
            tracked.Size = entity.Size;
            tracked.Dimension = entity.Dimension;
            tracked.Weight = entity.Weight;
            tracked.Category = entity.Category;
            tracked.Currency = entity.Currency;
            tracked.LowestRecordedPrice = entity.LowestRecordedPrice;
            tracked.HighestRecordedPrice = entity.HighestRecordedPrice;
            tracked.ImageUrl = entity.ImageUrl;
            tracked.OfferMerchant = entity.OfferMerchant;
            tracked.OfferDomain = entity.OfferDomain;
            tracked.OfferTitle = entity.OfferTitle;
            tracked.OfferCurrency = entity.OfferCurrency;
            tracked.OfferListPrice = entity.OfferListPrice;
            tracked.OfferPrice = entity.OfferPrice;
            tracked.OfferShipping = entity.OfferShipping;
            tracked.OfferCondition = entity.OfferCondition;
            tracked.OfferAvailability = entity.OfferAvailability;
            tracked.OfferLink = entity.OfferLink;
            tracked.OfferUpdatedT = entity.OfferUpdatedT;

            await _db.SaveChangesAsync();
        }

        public async Task<ItemData> SaveAsync(ItemData entity)
        {
            if (entity.Id == 0)
            {
                return await CreateAsync(entity);
            }

            await UpdateAsync(entity);
            return await GetByIdAsync(entity.Id) ?? entity;
        }

        public async Task<ItemData[]> SearchLocalAsync(string filter)
        {
            var q = _db.ItemData.AsQueryable();
            if (!string.IsNullOrWhiteSpace(filter))
            {
                var term = filter.ToLower();
                q = q.Where(x => x.Upc.Contains(filter) || (x.Title ?? "").ToLower().Contains(term));
            }
            return await q.OrderByDescending(x => x.RetrievedAt).ToArrayAsync();
        }

        public async Task<ItemData[]> SearchAsync(string? upcFilter, string? titleFilter)
        {
            var q = _db.ItemData.AsQueryable();
            if (!string.IsNullOrWhiteSpace(upcFilter))
                q = q.Where(x => x.Upc == upcFilter);
            if (!string.IsNullOrWhiteSpace(titleFilter))
            {
                var term = titleFilter.ToLower();
                q = q.Where(x => (x.Title ?? "").ToLower().Contains(term));
            }
            return await q.OrderByDescending(x => x.RetrievedAt).ToArrayAsync();
        }

        public async Task<ItemData[]> SearchWithLookupAsync(string? upcFilter, string? titleFilter)
        {
            if (!string.IsNullOrWhiteSpace(upcFilter))
            {
                var items = await SearchAsync(upcFilter, null);
                if (items.Length > 0)
                {
                    return items;
                }

                var item = await GetUpcDataByUpcAsync(upcFilter);
                if (item is not null)
                {
                    return [item];
                }
            }

            return await SearchAsync(null, titleFilter);
        }

        public async Task DeleteAsync(ItemData entity)
        {
            var tracked = await _db.ItemData.FirstOrDefaultAsync(x => x.Id == entity.Id);
            if (tracked is null)
            {
                return;
            }

            _db.ItemData.Remove(tracked);
            await _db.SaveChangesAsync();
        }

        public async Task<ItemData[]> GetAllAsync() =>
            await _db.ItemData.OrderByDescending(x => x.RetrievedAt).ToArrayAsync();

        public async Task<(int LocationCount, int ShoppingListCount)> GetUsageCountsAsync(int itemDataId)
        {
            var locationCount = await _db.LocationItems.CountAsync(li => li.ItemDataId == itemDataId);
            var shoppingListCount = await _db.ShoppingListItems.CountAsync(sli => sli.ItemDataId == itemDataId);
            return (locationCount, shoppingListCount);
        }

        private async Task EnsureUpcIsUniqueAsync(string upc, int? excludeId)
        {
            var duplicate = await _db.ItemData.AnyAsync(x =>
                x.Upc == upc && (!excludeId.HasValue || x.Id != excludeId.Value));

            if (duplicate)
            {
                throw new InvalidOperationException($"A product with UPC '{upc}' already exists.");
            }
        }
    }
}
