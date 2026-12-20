using System.Windows;

namespace StrafeTrainer.Windows;

/// <summary>
/// Control window of the trainer. Hosts settings and start/stop controls; the strafe overlay
/// itself is a separate click-through window added in a later milestone.
/// </summary>
public partial class MainWindow : Window
{
    /// <summary>Creates the window and loads its XAML layout.</summary>
    public MainWindow()
    {
        InitializeComponent();
    }
}
