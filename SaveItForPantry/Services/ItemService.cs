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

            var existing = await FindTrackedByUpcAsync(upc);
            if (existing != null)
            {
                return existing;
            }

            try
            {
                var apiItem = await LookupUpcFromApiAsync(upc);
                if (apiItem is null)
                {
                    return null;
                }

                var newUpcData = new ItemData
                {
                    Upc = string.IsNullOrWhiteSpace(apiItem.upc) ? upc : apiItem.upc.Trim(),
                    RetrievedAt = DateTime.UtcNow
                };
                ApplyApiItem(newUpcData, apiItem, upc);

                // Another request may have inserted the same UPC while we were calling the API.
                existing = await FindTrackedByUpcAsync(newUpcData.Upc);
                if (existing != null)
                {
                    return existing;
                }

                _db.ItemData.Add(newUpcData);
                try
                {
                    await _db.SaveChangesAsync();
                }
                catch (DbUpdateException ex)
                {
                    Detach(newUpcData);
                    _logger.LogWarning(ex, "UPC save conflict for {Upc}; reloading local row", newUpcData.Upc);
                    return await FindTrackedByUpcAsync(newUpcData.Upc)
                        ?? await FindTrackedByUpcAsync(upc);
                }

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
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected UPC lookup failure for {Upc}", upc);
                return null;
            }
        }

        /// <summary>
        /// Looks up the UPC API and returns a detached preview for review.
        /// Does not write to the database — caller should SaveAsync after accepting.
        /// Preserves Id, Color, and Size from the existing item.
        /// </summary>
        public async Task<ItemData?> FetchUpcFromApiAsync(string upc, int existingItemId)
        {
            if (string.IsNullOrWhiteSpace(upc))
            {
                return null;
            }

            upc = upc.Trim();

            var existing = await GetByIdAsync(existingItemId);
            if (existing is null)
            {
                return null;
            }

            try
            {
                var apiItem = await LookupUpcFromApiAsync(upc);
                if (apiItem is null)
                {
                    return null;
                }

                var preview = new ItemData
                {
                    Id = existing.Id,
                    Color = existing.Color,
                    Size = existing.Size,
                    RetrievedAt = DateTime.UtcNow
                };
                ApplyApiItem(preview, apiItem, upc);
                return preview;
            }
            catch (HttpRequestException ex)
            {
                _logger.LogWarning(ex, "UPC API HTTP error during rescan for {Upc} (status {StatusCode})", upc, ex.StatusCode);
                return null;
            }
            catch (NotSupportedException ex)
            {
                _logger.LogWarning(ex, "UPC API returned unsupported content during rescan for {Upc}", upc);
                return null;
            }
            catch (JsonException ex)
            {
                _logger.LogWarning(ex, "UPC API JSON parse failed during rescan for {Upc}", upc);
                return null;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected UPC rescan failure for {Upc}", upc);
                return null;
            }
        }

        private async Task<Item?> LookupUpcFromApiAsync(string upc)
        {
            var client = _httpFactory.CreateClient("upc");
            var url = $"prod/trial/lookup?upc={Uri.EscapeDataString(upc)}";
            var resp = await client.GetFromJsonAsync<UPCLookUpResponse>(url, _jsonOptions);

            if (resp?.items is null || resp.items.Length == 0)
            {
                return null;
            }

            return resp.items[0];
        }

        private static void ApplyApiItem(ItemData target, Item apiItem, string fallbackUpc)
        {
            target.Upc = string.IsNullOrWhiteSpace(apiItem.upc) ? fallbackUpc : apiItem.upc.Trim();
            target.Ean = apiItem.ean;
            target.Title = apiItem.title;
            target.Description = apiItem.description;
            target.Brand = apiItem.brand;
            target.Model = apiItem.model;
            target.Dimension = apiItem.dimension;
            target.Weight = apiItem.weight;
            target.Category = apiItem.category;
            target.Currency = apiItem.currency;
            target.LowestRecordedPrice = apiItem.lowest_recorded_price;
            target.HighestRecordedPrice = apiItem.highest_recorded_price;

            target.ImageUrl = apiItem.images is { Length: > 0 } ? apiItem.images[0] : null;

            if (apiItem.offers is { Length: > 0 })
            {
                var offer = apiItem.offers[0];
                target.OfferMerchant = offer.merchant;
                target.OfferDomain = offer.domain;
                target.OfferTitle = offer.title;
                target.OfferCurrency = offer.currency;
                target.OfferListPrice = offer.list_price;
                target.OfferPrice = offer.price;
                target.OfferShipping = offer.shipping;
                target.OfferCondition = offer.condition;
                target.OfferAvailability = offer.availability;
                target.OfferLink = offer.link;
                target.OfferUpdatedT = offer.updated_t > 0
                    ? DateTimeOffset.FromUnixTimeSeconds(offer.updated_t).UtcDateTime
                    : null;
            }
            else
            {
                target.OfferMerchant = null;
                target.OfferDomain = null;
                target.OfferTitle = null;
                target.OfferCurrency = null;
                target.OfferListPrice = null;
                target.OfferPrice = null;
                target.OfferShipping = null;
                target.OfferCondition = null;
                target.OfferAvailability = null;
                target.OfferLink = null;
                target.OfferUpdatedT = null;
            }
        }

        public async Task<ItemData?> GetByIdAsync(int id) =>
            await _db.ItemData.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);

        public async Task<ItemData> CreateAsync(ItemData entity)
        {
            entity.Upc = entity.Upc.Trim();
            await EnsureUpcIsUniqueAsync(entity.Upc, excludeId: null);
            _db.ItemData.Add(entity);
            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateException ex)
            {
                Detach(entity);
                if (IsDuplicateKey(ex))
                {
                    throw new InvalidOperationException($"A product with UPC '{entity.Upc}' already exists.", ex);
                }

                throw;
            }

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
            tracked.RetrievedAt = entity.RetrievedAt;

            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateException ex)
            {
                Detach(tracked);
                if (IsDuplicateKey(ex))
                {
                    throw new InvalidOperationException($"A product with UPC '{entity.Upc}' already exists.", ex);
                }

                throw;
            }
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
                var term = filter.Trim().ToLower();
                q = q.Where(x =>
                    x.Upc.ToLower().Contains(term) ||
                    (x.Title ?? "").ToLower().Contains(term) ||
                    (x.Brand ?? "").ToLower().Contains(term));
            }
            return await q.OrderByDescending(x => x.RetrievedAt).ToArrayAsync();
        }

        public async Task<ItemData[]> SearchAsync(string? upcFilter, string? titleFilter)
        {
            var q = _db.ItemData.AsQueryable();
            if (!string.IsNullOrWhiteSpace(upcFilter))
            {
                var candidates = UpcCandidates(upcFilter);
                q = q.Where(x => candidates.Contains(x.Upc));
            }
            if (!string.IsNullOrWhiteSpace(titleFilter))
            {
                var term = titleFilter.Trim().ToLower();
                q = q.Where(x =>
                    (x.Title ?? "").ToLower().Contains(term) ||
                    (x.Brand ?? "").ToLower().Contains(term));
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
            if (excludeId is int id)
            {
                var currentUpc = await _db.ItemData.AsNoTracking()
                    .Where(x => x.Id == id)
                    .Select(x => x.Upc)
                    .FirstOrDefaultAsync();
                if (string.Equals(currentUpc, upc, StringComparison.Ordinal))
                {
                    return;
                }
            }

            var candidates = UpcCandidates(upc);
            var duplicate = await _db.ItemData.AnyAsync(x =>
                candidates.Contains(x.Upc) && (!excludeId.HasValue || x.Id != excludeId.Value));

            if (duplicate)
            {
                throw new InvalidOperationException($"A product with UPC '{upc}' already exists.");
            }
        }

        private async Task<ItemData?> FindTrackedByUpcAsync(string upc)
        {
            var term = upc.Trim();
            var candidates = UpcCandidates(term);
            var matches = await _db.ItemData.Where(x => candidates.Contains(x.Upc)).ToListAsync();
            return matches.FirstOrDefault(x => x.Upc == term) ?? matches.FirstOrDefault();
        }

        /// <summary>
        /// UPC-A (12) and EAN-13 (leading 0 plus the same 12 digits) are the same grocery barcode.
        /// </summary>
        private static List<string> UpcCandidates(string upc)
        {
            var term = upc.Trim();
            var candidates = new List<string>(2) { term };
            if (term.Length is 12 or 13 && term.All(char.IsDigit))
            {
                if (term.Length == 12)
                {
                    candidates.Add("0" + term);
                }
                else if (term[0] == '0')
                {
                    candidates.Add(term[1..]);
                }
            }

            return candidates;
        }

        private static bool IsDuplicateKey(DbUpdateException ex)
        {
            var message = ex.InnerException?.Message ?? ex.Message;
            return message.Contains("Duplicate", StringComparison.OrdinalIgnoreCase);
        }

        private void Detach(ItemData entity)
        {
            var entry = _db.Entry(entity);
            if (entry.State != EntityState.Detached)
            {
                entry.State = EntityState.Detached;
            }
        }
    }
}
