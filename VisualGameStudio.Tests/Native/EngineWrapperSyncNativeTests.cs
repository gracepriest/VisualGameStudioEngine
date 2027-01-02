using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using NUnit.Framework;
using static RaylibWrapper.FrameworkWrapper;

namespace VisualGameStudio.Tests.Native;

/// <summary>
/// The wrapper against the engine DLL that ships in IDE\: every declaration binds, and the functions
/// added or re-declared with <see cref="EngineWrapperSyncTests"/> do what they say when called from .NET.
/// None of these need a window or an audio device.
/// </summary>
[TestFixture]
public class EngineWrapperSyncNativeTests
{
    private const int Transform2D = 1; // COMP_TRANSFORM2D
    private const string Dll = "VisualGameStudioEngine.dll";

    private static void Native(Action body)
    {
        try { body(); }
        catch (DllNotFoundException) { Assert.Ignore(NativeEngineSkip.DllNotFound(Dll)); }
    }

    [Test]
    public void EveryWrapperDeclaration_ExistsInTheShippedDll() => Native(() =>
    {
        var path = Path.Combine(AppContext.BaseDirectory, Dll);
        if (!NativeLibrary.TryLoad(path, out var handle)) throw new DllNotFoundException(Dll);

        var missing = typeof(RaylibWrapper.FrameworkWrapper)
            .GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            .Select(m => m.GetCustomAttribute<DllImportAttribute>())
            .Where(a => a != null)
            .Select(a => a!.EntryPoint!)
            .Where(e => !NativeLibrary.TryGetExport(handle, e, out _))
            .ToList();

        Assert.That(missing, Is.Empty, "rebuild the engine and refresh IDE\\: the staged DLL lacks " + string.Join(", ", missing));
    });

    [Test]
    public void DropItem_AsksTheCallback_ThenRemoves() => Native(() =>
    {
        var potion = Framework_Item_Define("sync-potion", "");
        Framework_Item_SetStackable(potion, true, 10);
        var bag = Framework_Inventory_Create("sync-bag", 2);
        try
        {
            Assert.That(Framework_Inventory_AddItem(bag, potion, 5), Is.True);

            (int Slot, int Item, int Quantity) seen = default;
            var allow = false;
            RaylibWrapper.FrameworkWrapper.ItemDropCallback callback = (_, slot, item, quantity, _) =>
            {
                seen = (slot, item, quantity);
                return allow;
            };
            Framework_Inventory_SetDropCallback(bag, callback, IntPtr.Zero);

            Assert.That(Framework_Inventory_DropItem(bag, 0, 2), Is.False, "the callback refused");
            Assert.That(Framework_Inventory_CountItem(bag, potion), Is.EqualTo(5));
            Assert.That(seen, Is.EqualTo((0, potion, 2)));

            allow = true;
            Assert.That(Framework_Inventory_DropItem(bag, 0, 2), Is.True);
            Assert.That(Framework_Inventory_CountItem(bag, potion), Is.EqualTo(3));
            Assert.That(Framework_Inventory_DropItem(bag, 0, 4), Is.False, "more than the slot holds");
            Assert.That(Framework_Inventory_DropItem(bag, 1, 1), Is.False, "empty slot");
            GC.KeepAlive(callback);
        }
        finally
        {
            Framework_Inventory_Destroy(bag);
            Framework_Item_Undefine(potion);
        }
    });

    [Test]
    public void DropItem_SurvivesACallbackThatDestroysTheInventory() => Native(() =>
    {
        var coin = Framework_Item_Define("sync-coin", "");
        var bag = Framework_Inventory_Create("sync-doomed", 1);
        try
        {
            Framework_Inventory_AddItem(bag, coin, 1);
            RaylibWrapper.FrameworkWrapper.ItemDropCallback callback = (id, _, _, _, _) =>
            {
                Framework_Inventory_Destroy(id);
                return true;
            };
            Framework_Inventory_SetDropCallback(bag, callback, IntPtr.Zero);

            Assert.That(Framework_Inventory_DropItem(bag, 0, 1), Is.False);
            Assert.That(Framework_Inventory_IsValid(bag), Is.False);
            GC.KeepAlive(callback);
        }
        finally { Framework_Item_Undefine(coin); }
    });

    [Test]
    public void Inventory_IsFull_AndMoveItem() => Native(() =>
    {
        var gem = Framework_Item_Define("sync-gem", "");
        Framework_Item_SetStackable(gem, false, 1);
        var bag = Framework_Inventory_Create("sync-full", 2);
        try
        {
            Framework_Inventory_AddItem(bag, gem, 1);
            Assert.That(Framework_Inventory_IsFull(bag), Is.False);
            Assert.That(Framework_Inventory_MoveItem(bag, 0, 1), Is.True);
            Assert.That(Framework_Inventory_IsSlotEmpty(bag, 0), Is.True);
            Framework_Inventory_AddItem(bag, gem, 1);
            Assert.That(Framework_Inventory_IsFull(bag), Is.True);
            Assert.That(Framework_Inventory_IsFull(-1), Is.False);
        }
        finally
        {
            Framework_Inventory_Destroy(bag);
            Framework_Item_Undefine(gem);
        }
    });

    [Test]
    public void Equipment_TakesANameAndASlot() => Native(() =>
    {
        var sword = Framework_Item_Define("sync-sword", "");
        Framework_Item_SetStatFloat(sword, "attack", 2.5f);
        var gear = Framework_Equipment_Create("sync-hero");
        try
        {
            Assert.That(Framework_Equipment_GetByName("sync-hero"), Is.EqualTo(gear));
            Assert.That(Framework_Equipment_Equip(gear, sword, 6), Is.True);
            Assert.That(Framework_Equipment_GetItemAt(gear, 6), Is.EqualTo(sword));
            Assert.That(Framework_Equipment_GetTotalStatFloat(gear, "attack"), Is.EqualTo(2.5f));
        }
        finally
        {
            Framework_Equipment_Destroy(gear);
            Framework_Item_Undefine(sword);
        }
    });

    [Test]
    public void LootTable_RollsWhatWasAdded_UntilCleared() => Native(() =>
    {
        var table = Framework_LootTable_Create("sync-loot");
        try
        {
            Assert.That(Framework_LootTable_GetByName("sync-loot"), Is.EqualTo(table));
            Assert.That(Framework_LootTable_GetByName("sync-none"), Is.EqualTo(-1));

            Framework_LootTable_AddEntry(table, 42, 1.0f, 3, 3);
            var quantity = 0;
            Assert.That(Framework_LootTable_Roll(table, ref quantity), Is.EqualTo(42));
            Assert.That(quantity, Is.EqualTo(3));

            int[] items = new int[4], quantities = new int[4];
            Framework_LootTable_RollMultiple(table, 4, items, quantities, 4);
            Assert.That(items, Is.All.EqualTo(42));
            Assert.That(quantities, Is.All.EqualTo(3));

            Framework_LootTable_ClearEntries(table);
            Assert.That(Framework_LootTable_Roll(table, ref quantity), Is.EqualTo(-1));
            Assert.That(quantity, Is.EqualTo(0));
        }
        finally { Framework_LootTable_Destroy(table); }
    });

    [Test]
    public void DestroyingALootTable_KeepsTheNameOfALaterOne() => Native(() =>
    {
        var old = Framework_LootTable_Create("sync-same");
        var current = Framework_LootTable_Create("sync-same");
        Framework_LootTable_Destroy(old);
        Assert.That(Framework_LootTable_GetByName("sync-same"), Is.EqualTo(current));
        Framework_LootTable_Destroy(current);
        Assert.That(Framework_LootTable_GetByName("sync-same"), Is.EqualTo(-1));
    });

    [Test]
    public void Path_Reverse_SwapsTheEnds() => Native(() =>
    {
        var grid = Framework_NavGrid_Create(8, 8, 10f);
        var path = Framework_Path_FindCell(grid, 0, 0, 7, 0);
        try
        {
            var last = Framework_Path_GetLength(path) - 1;
            Assert.That(last, Is.GreaterThan(0));
            float firstX = 0, firstY = 0, lastX = 0, lastY = 0, x = 0, y = 0;
            Framework_Path_GetWaypoint(path, 0, ref firstX, ref firstY);
            Framework_Path_GetWaypoint(path, last, ref lastX, ref lastY);
            Assert.That(firstX, Is.Not.EqualTo(lastX));

            Framework_Path_Reverse(path);

            Framework_Path_GetWaypoint(path, 0, ref x, ref y);
            Assert.That((x, y), Is.EqualTo((lastX, lastY)));
            Framework_Path_GetWaypoint(path, last, ref x, ref y);
            Assert.That((x, y), Is.EqualTo((firstX, firstY)));
        }
        finally
        {
            Framework_Path_Destroy(path);
            Framework_NavGrid_Destroy(grid);
        }
    });

    [Test]
    public void Skeleton_IsFoundByName_AndReportsItsAnimation() => Native(() =>
    {
        var first = Framework_Skeleton_Create("sync-bones");
        var second = Framework_Skeleton_Create("sync-bones");
        try
        {
            Assert.That(Framework_Skeleton_GetByName("sync-bones"), Is.EqualTo(Math.Min(first, second)));
            Assert.That(Framework_Skeleton_GetByName("sync-none"), Is.EqualTo(-1));
            Assert.That(Framework_Skeleton_GetCurrentAnimation(first), Is.EqualTo(-1));

            Framework_Skeleton_CreateAnimation(first, "idle", 1f);
            var walk = Framework_Skeleton_CreateAnimation(first, "walk", 1f);
            Framework_Skeleton_PlayAnimation(first, walk, true);
            Assert.That(Framework_Skeleton_GetCurrentAnimation(first), Is.EqualTo(walk));
        }
        finally
        {
            Framework_Skeleton_Destroy(first);
            Framework_Skeleton_Destroy(second);
        }
    });

    [Test]
    public void ReturnedStrings_AreReadableTwice() => Native(() =>
    {
        // Declared as String, the marshaller freed the engine's own memory after the first read.
        for (var i = 0; i < 2; i++)
            Assert.That(Marshal.PtrToStringAnsi(Framework_Component_GetFieldName(Transform2D, 0)), Is.Not.Null.And.Not.Empty);
    });

    [Test]
    public void ResourceHelpers_CountAndDestroyInventories() => Native(() =>
    {
        var before = Framework_Resource_GetInventoryCount();
        Framework_Inventory_Create("sync-count", 1);
        Assert.That(Framework_Resource_GetInventoryCount(), Is.EqualTo(before + 1));

        Framework_Resource_DestroyAllInventories();
        Assert.That(Framework_Resource_GetInventoryCount(), Is.EqualTo(0));
    });
}
