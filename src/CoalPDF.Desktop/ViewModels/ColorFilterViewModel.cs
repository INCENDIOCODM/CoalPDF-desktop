using CommunityToolkit.Mvvm.ComponentModel;
using CoalPDF.Core;

namespace CoalPDF.Desktop.ViewModels;

public sealed partial class ColorFilterViewModel(ColorFilterSettings settings) : ObservableObject
{
    [ObservableProperty] private ColorFilterSettings filters = settings;
}
