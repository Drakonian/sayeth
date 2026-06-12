using System.Windows;
using HearMe.App.ViewModels;

namespace HearMe.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Closing += (_, _) =>
        {
            if (DataContext is MainViewModel vm)
            {
                vm.SaveConfig();
                vm.Dispose();
            }
        };
    }
}
