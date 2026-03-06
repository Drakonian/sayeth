using System.Windows;
using GameVoice.App.ViewModels;

namespace GameVoice.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Closing += (_, _) =>
        {
            if (DataContext is MainViewModel vm)
                vm.Dispose();
        };
    }
}
