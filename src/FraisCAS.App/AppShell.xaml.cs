using FraisCAS.Views;

namespace FraisCAS;

public partial class AppShell : Shell
{
    public AppShell()
    {
        InitializeComponent();
        Routing.RegisterRoute("course", typeof(CourseEditPage));
        Routing.RegisterRoute("settlement", typeof(SettlementPage));
        Routing.RegisterRoute("section", typeof(SectionEditPage));
    }
}
