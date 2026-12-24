using HB.Client.Tree.ComponentModel;
using HB.Client.Tree.Nodes;
using HB.Contracts;

using HB.Localization;

namespace HB.Client.Tree.Commands;

internal sealed class OlapDetailCommand(HbOlapDetailLevel? level = null) : HbTreeNodeCommand
{
    internal static string Label(HbOlapDetailLevel level) => level switch
    {
        HbOlapDetailLevel.Year => HbText.Get(HbKeys.Tree.Command.OlapByYears),
        HbOlapDetailLevel.Quarter => HbText.Get(HbKeys.Tree.Command.OlapByQuarters),
        HbOlapDetailLevel.Month => HbText.Get(HbKeys.Tree.Command.OlapByMonths),
        _ => throw new ArgumentOutOfRangeException(nameof(level))
    };

    public override string Name => level.HasValue ? Label(level.Value) : HbText.Get(HbKeys.Tree.Command.OlapDetailLevel);
    public override string ImageKey => HbIcons.Period;
    public override IEnumerable<HbTreeNodeCommand> Items => level.HasValue ? [] :
        Enum.GetValues<HbOlapDetailLevel>().Select(l => new OlapDetailCommand(l));

    public override void Invoke(IHbTree tree, IHbTreeNode node)
    {
        if (node is OlapReportsNode catalog && level.HasValue && catalog.DetailLevel != level.Value)
        {
            catalog.DetailLevel = level.Value;
            tree.Refresh(node);
        }
    }
}

internal sealed class OpenOlapCommand : HbTreeNodeCommand
{
    public override string Name => HbText.Get(HbKeys.Tree.Olap.OpenInExcel);
    public override string ImageKey => HbIcons.Olap;
    public override void Invoke(IHbTree tree, IHbTreeNode node) => node.Invoke();
}
