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

        public async Task AddItemToShoppingListAsync(int shoppingListId, int itemDataId, int quantityToBuy)
        {
            if (quantityToBuy <= 0)
            {
                return;
            }

            var listExists = await _db.ShoppingLists.AnyAsync(sl => sl.Id == shoppingListId);
            var itemExists = await _db.ItemData.AnyAsync(i => i.Id == itemDataId);
            if (!listExists || !itemExists)
            {
                return;
            }

            var existingItem = await _db.ShoppingListItems
                .FirstOrDefaultAsync(sli => sli.ShoppingListId == shoppingListId && sli.ItemDataId == itemDataId);

            if (existingItem != null)
            {
                existingItem.Quantity += quantityToBuy;
            }
            else
            {
                var item = new ShoppingListItem
                {
                    ShoppingListId = shoppingListId,
                    ItemDataId = itemDataId,
                    Quantity = quantityToBuy
                };
                _db.ShoppingListItems.Add(item);
            }
            await _db.SaveChangesAsync();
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
