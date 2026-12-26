using Dalamud.Game.Inventory;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;
using QuestManager = FFXIVClientStructs.FFXIV.Client.Game.QuestManager;

namespace XIVHeadless;

internal sealed class ContextReader(IGameInventory inventory, IFateTable fates, IDataManager data)
{
    private static readonly GameInventoryType[] Bags = [GameInventoryType.Inventory1,
        GameInventoryType.Inventory2, GameInventoryType.Inventory3, GameInventoryType.Inventory4];

    public unsafe Context Read(bool knownLayout)
    {
        List<string> missing = [];
        int? free = null, capacity = null;
        try
        {
            int total = 0, empty = 0;
            foreach (var bag in Bags)
                foreach (var slot in inventory.GetInventoryItems(bag))
                {
                    total++;
                    if (slot.IsEmpty) empty++;
                }
            if (total > 0) { free = empty; capacity = total; }
            else missing.Add("inventory");
        }
        catch { missing.Add("inventory"); }

        List<QuestInfo> quests = [];
        try
        {
            var manager = knownLayout ? QuestManager.Instance() : null;
            if (manager != null)
            {
                foreach (var entry in manager->TrackedQuests)
                {
                    if (entry.QuestType != 1 || entry.Index >= manager->NormalQuests.Length) continue;
                    var q = manager->NormalQuests[entry.Index];
                    if (q.QuestId == 0) continue;
                    uint id = q.QuestId;
                    var sheet = data.GetExcelSheet<Quest>();
                    var row = sheet.GetRowOrDefault(0x10000u + id) ?? sheet.GetRowOrDefault(id);
                    quests.Add(new(id, row?.Name.ToString() ?? $"#{id}", q.Sequence));
                }
            }
            else missing.Add("quests");
        }
        catch { missing.Add("quests"); }
        FieldEvent[] events = [];
        try
        {
            events = fates.Where(f => f != null).Take(48).Select(f =>
                new FieldEvent(f.FateId, f.Name.TextValue, new(f.Position.X, f.Position.Y, f.Position.Z),
                    f.Progress, f.TimeRemaining)).ToArray();
        }
        catch { missing.Add("fates"); }
        return new(free, capacity, quests.ToArray(), events, missing.ToArray());
    }
}
