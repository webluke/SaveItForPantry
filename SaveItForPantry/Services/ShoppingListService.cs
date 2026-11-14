using Microsoft.EntityFrameworkCore;
using SaveItForPantry.Data;

namespace SaveItForPantry.Services
{
    public class ShoppingListService
    {
        private readonly ApplicationDbContext _db;

        public ShoppingListService(ApplicationDbContext db)
        {
            _db = db;
        }

        public async Task<List<ShoppingList>> GetShoppingListsAsync()
        {
            return await _db.ShoppingLists
                .Include(sl => sl.Items)
                .ThenInclude(sli => sli.ItemData)
                .ToListAsync();
        }

        public async Task<ShoppingList?> GetShoppingListByIdAsync(int id)
        {
            return await _db.ShoppingLists
                .Include(sl => sl.Items)
                .ThenInclude(sli => sli.ItemData)
                .FirstOrDefaultAsync(sl => sl.Id == id);
        }

        public async Task<ShoppingList> CreateShoppingListAsync(ShoppingList shoppingList)
        {
            _db.ShoppingLists.Add(shoppingList);
            await _db.SaveChangesAsync();
            return shoppingList;
        }

        public async Task<List<ShoppingListItem>> GetItemsForProductAsync(int itemDataId)
        {
            return await _db.ShoppingListItems
                .AsNoTracking()
                .Include(sli => sli.ShoppingList)
                .Where(sli => sli.ItemDataId == itemDataId)
                .ToListAsync();
        }

        public async Task AddItemToShoppingListAsync(int shoppingListId, int itemDataId, int quantityToBuy)
        {
            if (quantityToBuy <= 0)
            {
                throw new InvalidOperationException("Quantity must be at least 1.");
            }

            var listExists = await _db.ShoppingLists.AnyAsync(sl => sl.Id == shoppingListId);
            var itemExists = await _db.ItemData.AnyAsync(i => i.Id == itemDataId);
            if (!listExists || !itemExists)
            {
                throw new InvalidOperationException("That shopping list or product no longer exists.");
            }

            var existingItem = await _db.ShoppingListItems
                .FirstOrDefaultAsync(sli => sli.ShoppingListId == shoppingListId && sli.ItemDataId == itemDataId);

            ShoppingListItem? added = null;
            if (existingItem != null)
            {
                existingItem.Quantity += quantityToBuy;
            }
            else
            {
                added = new ShoppingListItem
                {
                    ShoppingListId = shoppingListId,
                    ItemDataId = itemDataId,
                    Quantity = quantityToBuy
                };
                _db.ShoppingListItems.Add(added);
            }

            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                if (added is not null)
                {
                    _db.Entry(added).State = EntityState.Detached;
                }
                else if (existingItem is not null)
                {
                    await _db.Entry(existingItem).ReloadAsync();
                }

                throw;
            }
        }

        public async Task RemoveItemFromShoppingListAsync(int itemId)
        {
            var item = await _db.ShoppingListItems.FindAsync(itemId);
            if (item != null)
            {
                _db.ShoppingListItems.Remove(item);
                await _db.SaveChangesAsync();
            }
        }

        public async Task UpdateShoppingListAsync(ShoppingList shoppingList)
        {
            var tracked = await _db.ShoppingLists.FirstOrDefaultAsync(sl => sl.Id == shoppingList.Id);
            if (tracked is null)
            {
                return;
            }

            tracked.Name = shoppingList.Name.Trim();
            await _db.SaveChangesAsync();
        }

        public async Task DeleteShoppingListAsync(int id)
        {
            var list = await _db.ShoppingLists
                .Include(sl => sl.Items)
                .FirstOrDefaultAsync(sl => sl.Id == id);
            if (list is null)
            {
                return;
            }

            _db.ShoppingListItems.RemoveRange(list.Items);
            _db.ShoppingLists.Remove(list);
            await _db.SaveChangesAsync();
        }

        public async Task UpdateShoppingListItemAsync(ShoppingListItem item)
        {
            var existingItem = await _db.ShoppingListItems.FindAsync(item.Id);
            if (existingItem != null)
            {
                existingItem.Quantity = item.Quantity;
                existingItem.InCart = item.InCart;
                await _db.SaveChangesAsync();
            }
        }
    }
}
