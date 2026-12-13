using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using CoalPDF.Desktop.Assets;
using CoalPDF.Desktop.Controls;
using CoalPDF.Desktop.ViewModels;

namespace CoalPDF.Desktop.Views;

public sealed partial class MainWindow
{
    private const double DefaultDrawerWidth = 190;
    private const double DefaultInspectorWidth = 270;
    private bool drawerWidthAdjusted;
    private bool inspectorWidthAdjusted;
    private bool wideWorkspace;
    private double drawerWidth = DefaultDrawerWidth;
    private double inspectorWidth = DefaultInspectorWidth;
    private AppChromeTheme appTheme = AppChromeTheme.All[0];
    private bool updatingTheme;
    private readonly Dictionary<AppChromeTheme, Button> appThemeChips = [];
    private bool syncingZoom;
    private bool draggingZoom;

    private Slider ZoomSlider => Part<Slider>(StatusBar, nameof(ZoomSlider));
    private bool presenting;
    private bool presentationWasFullscreen;
    private LaserOverlay? laser;
    private (string Fit, double Zoom, RadioButton Mode) presentationLayout;
    private TabDrag? tabDrag;

    private sealed class TabDrag(DocumentTabViewModel source, IPointer pointer, Point start)
    {
        public DocumentTabViewModel Source { get; } = source;
        public IPointer Pointer { get; } = pointer;
        public Point Start { get; } = start;
        public bool Started { get; set; }
        public ListBoxItem? Destination { get; set; }
    }

    private GridSplitter DrawerSplitter => View<GridSplitter>(nameof(DrawerSplitter));
    private GridSplitter InspectorSplitter => View<GridSplitter>(nameof(InspectorSplitter));
    private TextBox DrawerFilter => Part<TextBox>(Sidebar, nameof(DrawerFilter));

    private void WireChrome()
    {
        var picker = Part<ComboBox>(FilterDrawer, "AppThemePicker");
        picker.ItemsSource = AppChromeTheme.All.Select(theme => theme.Name).ToArray();
        var themeNames = new[] { "Adobe Dark", "Adobe Light (Porcelain)", "Midnight", "Warm Sepia", "Nordic Blue" };
        var chips = Part<WrapPanel>(FilterDrawer, "AppThemeChips");
        for (var i = 0; i < AppChromeTheme.All.Length; i++)
        {
            var theme = AppChromeTheme.All[i];
            var chip = new Button { Content = themeNames[i], Classes = { "theme-chip" } };
            ToolTip.SetTip(chip, theme.Name);
            chip.Click += (_, _) => ApplyAppTheme(theme);
            chips.Children.Add(chip);
            appThemeChips.Add(theme, chip);
        }
        ApplyAppTheme(AppChromeTheme.FromName(workspace.AppTheme));
        picker.SelectionChanged += (_, _) =>
        {
            if (!updatingTheme && picker.SelectedItem is string name) ApplyAppTheme(AppChromeTheme.FromName(name));
        };
        Part<Button>(Chrome, "ThemeStudioButton").Click += (_, _) => ShowThemeStudio();
        Part<Button>(FilterDrawer, "CloseInspector").Click += (_, _) => SetInspectorVisible(false);
        Part<Button>(Chrome, "SettingsButton").Flyout = BuildSettingsMenu();
        Part<Button>(FilterDrawer, "InspectorSettings").Flyout = BuildSettingsMenu();
        WireZoomControls();
        Part<Button>(Chrome, "HelpButton").Flyout = new Flyout
        {
            Content = new StackPanel
            {
                Spacing = 6,
                Children =
                {
                    new TextBlock { Text = "Keyboard shortcuts", FontWeight = FontWeight.SemiBold },
                    new TextBlock { Text = "Ctrl+O  Open PDF" },
                    new TextBlock { Text = "Ctrl+F  Search document" },
                    new TextBlock { Text = "Ctrl++ / Ctrl+−  Zoom" },
                    new TextBlock { Text = "Ctrl+I  Toggle Smart Dark" },
                    new TextBlock { Text = "F5  Presentation · F11  Full screen" }
                }
            }
        };
        SizeChanged += (_, _) => UpdateChromeForWidth();
        WireTintSwatch(BackgroundTint);
        WireTintSwatch(ForegroundTint);

        DrawerFilter.TextChanged += (_, _) =>
        {
            outlineShown = null;
            RefreshOutline();
            RefreshAuxiliaryLists();
        };
        PageCount.Click += (_, _) => ShowDocumentStats();

        WireSplitter(DrawerSplitter, Sidebar);
        WireSplitter(InspectorSplitter, FilterDrawer);

        if (Content is Grid root)
        {
            laser = new LaserOverlay { IsVisible = false, Cursor = new Cursor(StandardCursorType.Cross) };
            Grid.SetRow(laser, 2);
            root.Children.Insert(root.Children.IndexOf(View<Canvas>("ReadingOverlays")), laser);
            if (!OperatingSystem.IsMacOS()) AddResizeZones(root);
        }
    }

    private void ApplyAppTheme(AppChromeTheme theme)
    {
        appTheme = theme;
        theme.Apply();
        workspace.AppTheme = theme.Name;
        if (theme.Light) workspace.LightAppTheme = theme.Name;
        else workspace.DarkAppTheme = theme.Name;
        updatingTheme = true;
        Part<ComboBox>(FilterDrawer, "AppThemePicker").SelectedItem = theme.Name;
        foreach (var (candidate, chip) in appThemeChips)
            chip.Classes.Set("selected-chip", candidate == theme);
        updatingTheme = false;
        UpdateBackdrop();
        DismissSelectionToolbar();
        if (IsVisible)
        {
            if (workspace.SyncPdfWithAppTheme) SetDark(!theme.Light);
            SaveSettings();
        }
    }

    private double PreferredDrawerWidth => wideWorkspace ? 248 : DefaultDrawerWidth;
    private double PreferredInspectorWidth => wideWorkspace ? 324 : DefaultInspectorWidth;

    private void UpdateChromeForWidth()
    {
        TitleBar.Classes.Set("compact-title", ClientSize.Width < 1400);
        UpdateTabOpenButton();
        var wide = Bounds.Width >= 1500;
        if (wideWorkspace == wide) return;
        wideWorkspace = wide;
        Classes.Set("wide-workspace", wide);

        if (!drawerWidthAdjusted)
        {
            drawerWidth = PreferredDrawerWidth;
            AnimateDock(Sidebar, drawerOpen && !distractionFree, drawerWidth, immediate: true);
        }
        if (!inspectorWidthAdjusted)
        {
            inspectorWidth = PreferredInspectorWidth;
            AnimateDock(FilterDrawer, FiltersButton.IsChecked == true && !distractionFree, inspectorWidth, immediate: true);
        }
    }

    private void UpdateTabOpenButton()
    {
        var narrow = Bounds.Width is > 0 and < 1000;
        Tabs.Classes.Set("narrow-tabs", narrow);
        OpenButton.IsVisible = narrow || workspace.Active is null;
    }

    private void SetInspectorVisible(bool visible)
    {
        FiltersButton.IsChecked = visible;
        AnimateDock(FilterDrawer, visible, inspectorWidth);
    }

    private void ShowThemeStudio()
    {
        SetInspectorVisible(true);
        Part<ScrollViewer>(FilterDrawer, "InspectorScroll").Offset = default;
    }

    private MenuFlyout BuildSettingsMenu()
    {
        var menu = new MenuFlyout();
        Add("Theme Studio", ShowThemeStudio);
        Add("Switch light / dark app theme", () => ApplyAppTheme(
            AppChromeTheme.FromName(appTheme.Light ? workspace.DarkAppTheme : workspace.LightAppTheme, !appTheme.Light)));
        Add("Toggle PDF filter sync", () =>
        {
            workspace.SyncPdfWithAppTheme = !workspace.SyncPdfWithAppTheme;
            if (workspace.SyncPdfWithAppTheme) SetDark(!appTheme.Light);
            SaveSettings();
        });
        AddUpdateMenuItems(menu);
        Add("Save annotations", SaveAnnotations);
        var export = new MenuItem { Header = "Export flattened PDF…" };
        export.Click += async (_, _) => await Export();
        menu.Items.Add(export);
        return menu;

        void Add(string caption, Action action)
        {
            var item = new MenuItem { Header = caption };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
    }

    private void WireZoomControls()
    {
        Part<Button>(Ribbon, "RibbonZoomOut").Click += (_, _) => focusedPane.SmoothZoomOut();
        Part<Button>(Ribbon, "RibbonZoomIn").Click += (_, _) => focusedPane.SmoothZoomIn();
        Part<Button>(Ribbon, "RibbonFitWidth").Click += (_, _) => SetFit("Width");
        Part<Button>(Ribbon, "RibbonFitPage").Click += (_, _) => SetFit("Page");
        ZoomSlider.AddHandler(Thumb.DragStartedEvent, (_, _) => draggingZoom = true, handledEventsToo: true);
        ZoomSlider.AddHandler(Thumb.DragCompletedEvent, (_, _) => draggingZoom = false, handledEventsToo: true);
        ZoomSlider.PropertyChanged += (_, e) =>
        {
            if (!syncingZoom && e.Property == RangeBase.ValueProperty) focusedPane.SmoothZoomTo(ZoomSlider.Value / 100);
        };
    }

    private void SyncZoomControls()
    {
        ZoomLabel.Content = $"{focusedPane.Zoom:P0}";
        ZoomSlider.IsEnabled = focusedPane.Document is not null;
        if (draggingZoom) return;
        syncingZoom = true;
        ZoomSlider.Value = focusedPane.Zoom * 100;
        syncingZoom = false;
    }

    private void UpdateLayoutSelection() =>
        SingleLayout.IsChecked = BookToggle.IsChecked != true && SplitToggle.IsChecked != true && !workspace.Continuous;

    private void WireTabDrag(Control header, DocumentTabViewModel document)
    {
        header.AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (e.GetCurrentPoint(Tabs).Properties.PointerUpdateKind == PointerUpdateKind.LeftButtonPressed)
                tabDrag = new(document, e.Pointer, e.GetPosition(Tabs));
        }, RoutingStrategies.Tunnel);
    }

    private void ConfigureTabDragging()
    {
        Tabs.AddHandler(PointerMovedEvent, (_, e) =>
        {
            if (tabDrag is not { } drag || e.Pointer != drag.Pointer) return;
            if (!e.GetCurrentPoint(Tabs).Properties.IsLeftButtonPressed)
            {
                CancelTabDrag();
                return;
            }
            var position = e.GetPosition(Tabs);
            if (!drag.Started)
            {
                if (Math.Abs(position.X - drag.Start.X) < 7) return;
                drag.Started = true;
                e.Pointer.Capture(Tabs);
            }
            var destination = Tabs.GetVisualDescendants().OfType<ListBoxItem>().FirstOrDefault(tab =>
                tab.DataContext is DocumentTabViewModel candidate && candidate != drag.Source &&
                tab.TranslatePoint(default, Tabs) is { } origin &&
                new Rect(origin, tab.Bounds.Size).Contains(position));
            if (drag.Destination != destination)
            {
                drag.Destination?.Classes.Remove("tab-drop-target");
                drag.Destination = destination;
                destination?.Classes.Add("tab-drop-target");
            }
            e.Handled = true;
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        Tabs.AddHandler(PointerReleasedEvent, (_, e) =>
        {
            if (tabDrag is not { } drag || e.Pointer != drag.Pointer) return;
            var target = drag.Destination?.DataContext as DocumentTabViewModel;
            CancelTabDrag();
            if (!drag.Started) return;
            if (target is not null)
            {
                var tabs = workspace.Documents;
                var from = tabs.IndexOf(drag.Source);
                var to = tabs.IndexOf(target);
                if (from >= 0 && to >= 0 && from != to)
                {
                    synchronizing = true;
                    tabs.Move(from, to);
                    Tabs.SelectedItem = workspace.Active;
                    synchronizing = false;
                    SaveSettings();
                }
            }
            e.Handled = true;
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        Tabs.PointerCaptureLost += (_, e) =>
        {
            if (e.Source == Tabs) CancelTabDrag();
        };
    }

    private void CancelTabDrag()
    {
        if (tabDrag is not { } drag) return;
        tabDrag = null;
        drag.Destination?.Classes.Remove("tab-drop-target");
        if (drag.Pointer.Captured == Tabs) drag.Pointer.Capture(null);
    }

    private void CloseDocument(DocumentTabViewModel document)
    {
        workspace.Close(document);
        SaveSettings();
    }

    private bool HandleChromeShortcut(KeyEventArgs e)
    {
        if (e.Key == Key.F5)
        {
            TogglePresentation();
            return true;
        }
        if (presenting && e.Key is Key.Escape or Key.F11)
        {
            TogglePresentation();
            return true;
        }
        if (presenting && e.Key is Key.Left or Key.Right or Key.Up or Key.Down or Key.PageDown or Key.PageUp or Key.Space or Key.Home or Key.End)
        {
            var next = e.Key switch
            {
                Key.Home => 1,
                Key.End => workspace.Active?.Count ?? 1,
                Key.Left or Key.Up or Key.PageUp => PrimaryPane.Page - 1,
                _ => PrimaryPane.Page + 1
            };
            JumpPrimary(next);
            return true;
        }
        if (e.Key == Key.T && e.KeyModifiers.HasFlag(KeyModifiers.Control | KeyModifiers.Shift))
        {
            if (workspace.ReopenClosed()) SaveSettings();
            else SetStatus("No closed tabs to reopen");
            return true;
        }
        return false;
    }

    private void TogglePresentation()
    {
        if (!presenting && workspace.Active is null) return;
        presenting = !presenting;
        if (presenting)
        {
            presentationWasFullscreen = distractionFree;
            var previousMode = new[] { ReadMode, InkMode, OrganizerMode }.FirstOrDefault(mode => mode.IsChecked == true);
            presentationLayout = (PrimaryPane.FitMode, PrimaryPane.Zoom, previousMode ?? ReadMode);
            ReadMode.IsChecked = true;
            RefreshMode();
            EnableAutoScroll(false);
            DismissSelectionToolbar();
            PrimaryPane.SetDocument(workspace.Active, PrimaryPane.Page, false);
            PrimaryPane.SetFit("Page");
            if (!distractionFree) ToggleFullScreen();
        }
        else
        {
            PrimaryPane.SetDocument(workspace.Active, PrimaryPane.Page, workspace.Continuous);
            PrimaryPane.SetFit(presentationLayout.Fit);
            PrimaryPane.SetZoom(presentationLayout.Zoom);
            presentationLayout.Mode.IsChecked = true;
            RefreshMode();
            if (!presentationWasFullscreen && distractionFree) ToggleFullScreen();
        }
        RefreshSplit(reset: true);
        if (laser is not null)
        {
            laser.IsVisible = presenting;
            laser.Clear();
        }
        PrimaryPane.Focus();
    }

    private void WireSplitter(GridSplitter splitter, Control dock)
    {
        splitter.DragCompleted += (_, _) => RememberWidth();
        splitter.KeyUp += (_, _) => RememberWidth();
        splitter.AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (e.ClickCount != 2 || !e.GetCurrentPoint(splitter).Properties.IsLeftButtonPressed) return;
            var sidebar = dock == Sidebar;
            GetDockColumn(dock).Width = new GridLength(sidebar ? PreferredDrawerWidth : PreferredInspectorWidth);
            RememberWidth(manuallyAdjusted: false);
            e.Handled = true;
        }, RoutingStrategies.Tunnel);

        void RememberWidth(bool manuallyAdjusted = true)
        {
            var width = GetDockColumn(dock).Width.Value;
            if (dock == Sidebar)
            {
                drawerWidth = Math.Clamp(width, 160, 440);
                drawerWidthAdjusted = manuallyAdjusted;
            }
            else
            {
                inspectorWidth = Math.Clamp(width, 220, 440);
                inspectorWidthAdjusted = manuallyAdjusted;
            }
        }
    }

    private ColumnDefinition GetDockColumn(Control dock)
    {
        var columns = View<Grid>("StudioColumns").ColumnDefinitions;
        return columns[Grid.GetColumn(dock)];
    }

    private void WireTitleDragging()
    {
        PointerPressedEventArgs? start = null;
        Point origin = default;
        TitleBar.AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (e.GetCurrentPoint(this).Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed ||
                e.Source is not Visual source || source is Button or TextBox or ListBoxItem ||
                source.FindAncestorOfType<Button>() is not null || source.FindAncestorOfType<TextBox>() is not null ||
                source.FindAncestorOfType<ListBoxItem>() is not null) return;

            if (e.ClickCount == 2)
            {
                start = null;
                ToggleMaximized();
            }
            else
            {
                start = e;
                origin = e.GetPosition(null);
            }
            e.Handled = true;
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(PointerMovedEvent, (_, e) =>
        {
            if (start is not { } press || e.Pointer != press.Pointer) return;
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                start = null;
                return;
            }
            var displacement = e.GetPosition(null) - origin;
            if (Math.Max(Math.Abs(displacement.X), Math.Abs(displacement.Y)) < 4) return;
            start = null;
            BeginMoveDrag(press);
            e.Handled = true;
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerReleasedEvent, (_, _) => start = null, RoutingStrategies.Tunnel);
    }

    private void AddResizeZones(Grid root)
    {
        var zones = new Grid { ZIndex = 50 };
        Grid.SetRowSpan(zones, 4);
        root.Children.Add(zones);
        Add(WindowEdge.North, StandardCursorType.SizeNorthSouth, HorizontalAlignment.Stretch, VerticalAlignment.Top, double.NaN, 5);
        Add(WindowEdge.South, StandardCursorType.SizeNorthSouth, HorizontalAlignment.Stretch, VerticalAlignment.Bottom, double.NaN, 5);
        Add(WindowEdge.West, StandardCursorType.SizeWestEast, HorizontalAlignment.Left, VerticalAlignment.Stretch, 5, double.NaN);
        Add(WindowEdge.East, StandardCursorType.SizeWestEast, HorizontalAlignment.Right, VerticalAlignment.Stretch, 5, double.NaN);
        Add(WindowEdge.NorthWest, StandardCursorType.TopLeftCorner, HorizontalAlignment.Left, VerticalAlignment.Top, 10, 10);
        Add(WindowEdge.NorthEast, StandardCursorType.TopRightCorner, HorizontalAlignment.Right, VerticalAlignment.Top, 10, 10);
        Add(WindowEdge.SouthWest, StandardCursorType.BottomLeftCorner, HorizontalAlignment.Left, VerticalAlignment.Bottom, 10, 10);
        Add(WindowEdge.SouthEast, StandardCursorType.BottomRightCorner, HorizontalAlignment.Right, VerticalAlignment.Bottom, 10, 10);
        PropertyChanged += (_, e) =>
        {
            if (e.Property == WindowStateProperty) zones.IsVisible = WindowState == WindowState.Normal;
        };

        void Add(WindowEdge edge, StandardCursorType cursor, HorizontalAlignment horizontal, VerticalAlignment vertical,
            double width, double height)
        {
            var zone = new Border
            {
                Width = width, Height = height, HorizontalAlignment = horizontal, VerticalAlignment = vertical,
                Cursor = new Cursor(cursor), Background = Brushes.Transparent
            };
            zone.PointerPressed += (_, e) =>
            {
                if (WindowState != WindowState.Normal || !e.GetCurrentPoint(zone).Properties.IsLeftButtonPressed) return;
                BeginResizeDrag(edge, e);
                e.Handled = true;
            };
            zones.Children.Add(zone);
        }
    }
}
