using System.Windows;
using System.Windows.Controls;

namespace LauncherDIY.App;

// Buttons move into the details pane on wide windows. Measure the ones that
// remain instead of guessing the space from the width of the whole window.
public sealed class LibraryToolbarPanel : Panel
{
    private bool stacked;
    protected override Size MeasureOverride(Size available)
    {
        foreach (UIElement child in InternalChildren) child.Measure(available);
        var tools = InternalChildren[0].DesiredSize;
        var actions = InternalChildren[1].DesiredSize;
        stacked = tools.Width + actions.Width + 10 > available.Width;
        return stacked ? new(Math.Max(tools.Width,actions.Width),tools.Height + actions.Height + 6)
            : new(tools.Width + actions.Width + 10,Math.Max(tools.Height,actions.Height));
    }

    protected override Size ArrangeOverride(Size final)
    {
        var tools = InternalChildren[0];
        var actions = InternalChildren[1];
        var top = stacked ? tools.DesiredSize.Height + 6 : 0;
        tools.Arrange(new Rect(0,0,tools.DesiredSize.Width,stacked ? tools.DesiredSize.Height : final.Height));
        actions.Arrange(new Rect(0,top,final.Width,Math.Max(0,final.Height-top)));
        return final;
    }
}
