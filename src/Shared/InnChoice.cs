namespace XIVHeadless;

// Never guess an index. Accept a unique, exact check-in label only.
internal static class InnChoice
{
    internal static int Find(IReadOnlyList<string> labels)
    {
        if (labels.Count is < 2 or > 12) return -1;
        int choice = -1;
        for (int i = 0; i < labels.Count; i++)
        {
            // Japanese warp/WarpInnGridania, row 11.
            if (labels[i].Trim() != "客室に移動する") continue;
            if (choice >= 0) return -1;
            choice = i;
        }
        return choice;
    }
}
