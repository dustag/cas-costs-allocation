using FraisCAS.Views;

namespace FraisCAS;

/// <summary>Application shell: tab bar (courses, sections, settings) and detail page routes.</summary>
public partial class AppShell : Shell
{
    /// <summary>Initializes the shell and registers the routes of the pages pushed on top of the tabs.</summary>
    public AppShell()
    {
        InitializeComponent();
        Routing.RegisterRoute("course", typeof(CourseEditPage));
        Routing.RegisterRoute("settlement", typeof(SettlementPage));
        Routing.RegisterRoute("section", typeof(SectionEditPage));
    }
}
