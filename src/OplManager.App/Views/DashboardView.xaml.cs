using System.Windows;
using System.Windows.Controls;

namespace OplManager.Ui.Views;

public partial class DashboardView : UserControl, IPage
{
    private readonly AppState _state;

    public DashboardView(AppState state)
    {
        InitializeComponent();
        _state = state;
    }

    public void Refresh()
    {
        var games = _state.Data.Games;
        Total.Text = games.Count.ToString();
        Space.Text = Format.Size(games.Sum(g => g.Size));
        Discs.Text = $"{games.Count(g => g.Media == DiscMedia.DVD)} / {games.Count(g => g.Media == DiscMedia.CD)}";
        NoCover.Text = games.Count(g => g.CoverPath == null || !File.Exists(g.CoverPath)).ToString();
        Activities.ItemsSource = _state.Data.Activities.Take(20)
            .Select(a => $"{a.When:dd/MM HH:mm}  •  {a.Text}").ToList();
        Empty.Visibility = _state.Data.Activities.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }
}
