using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Multility.App.Views;

public partial class UnitConverterView : UserControl
{
    public UnitConverterView()
    {
        InitializeComponent();
        // Abre pronto para digitar.
        Loaded += (_, _) =>
        {
            ValueBox.Focus();
            ValueBox.SelectAll();
        };
    }
}
