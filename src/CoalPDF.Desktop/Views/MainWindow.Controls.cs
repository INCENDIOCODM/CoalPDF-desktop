using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using CoalPDF.Desktop.Controls;
using CoalPDF.Desktop.Views.Chrome;
using CoalPDF.Desktop.Views.Sidebars;
using CoalPDF.Desktop.Views.Viewport;

namespace CoalPDF.Desktop.Views;

public sealed partial class MainWindow
{
    private T View<T>(string name) where T : Control => this.FindControl<T>(name)!;
    private static T Part<T>(UserControl parent, string name) where T : Control => parent.FindControl<T>(name)!;

    private TitleTabBarView Chrome => View<TitleTabBarView>(nameof(Chrome));
    private Border TitleBar => Part<Border>(Chrome, nameof(TitleBar));
    private StackPanel CaptionButtons => Part<StackPanel>(Chrome, nameof(CaptionButtons));
    private Button MinimizeWindow => Part<Button>(Chrome, nameof(MinimizeWindow));
    private Button MaximizeWindow => Part<Button>(Chrome, nameof(MaximizeWindow));
    private Button CloseWindow => Part<Button>(Chrome, nameof(CloseWindow));
    private ListBox Tabs => Part<ListBox>(Chrome, nameof(Tabs));
    private Button OpenButton => Part<Button>(Chrome, nameof(OpenButton));
    private Button RecentButton => Part<Button>(Chrome, nameof(RecentButton));
    private Button SaveInk => Part<Button>(FilterDrawer, nameof(SaveInk));
    private TextBox SearchBox => Part<TextBox>(Chrome, nameof(SearchBox));
    private ToggleButton FiltersButton => Part<ToggleButton>(Chrome, nameof(FiltersButton));

    private ModeRibbonView Ribbon => View<ModeRibbonView>(nameof(Ribbon));
    private RadioButton ReadMode => Part<RadioButton>(Ribbon, nameof(ReadMode));
    private RadioButton InkMode => Part<RadioButton>(Ribbon, nameof(InkMode));
    private RadioButton OrganizerMode => Part<RadioButton>(Ribbon, nameof(OrganizerMode));
    private StackPanel ReadTools => Part<StackPanel>(Ribbon, nameof(ReadTools));
    private ToggleButton DarkButton => Part<ToggleButton>(Ribbon, nameof(DarkButton));
    private ComboBox PresetBox => Part<ComboBox>(Ribbon, nameof(PresetBox));
    private ToggleButton HandTool => Part<ToggleButton>(Ribbon, nameof(HandTool));
    private ToggleButton SelectTool => Part<ToggleButton>(Ribbon, nameof(SelectTool));
    private Button RotateLeft => Part<Button>(Ribbon, nameof(RotateLeft));
    private Button RotateRight => Part<Button>(Ribbon, nameof(RotateRight));
    private StackPanel InkTools => Part<StackPanel>(Ribbon, nameof(InkTools));
    private StackPanel InkButtons => Part<StackPanel>(Ribbon, nameof(InkButtons));
    private StackPanel InkSwatches => Part<StackPanel>(Ribbon, nameof(InkSwatches));
    private Button Thinner => Part<Button>(Ribbon, nameof(Thinner));
    private Button Thicker => Part<Button>(Ribbon, nameof(Thicker));
    private StackPanel OrganizerTools => Part<StackPanel>(Ribbon, nameof(OrganizerTools));
    private Button RotateSelected => Part<Button>(Ribbon, nameof(RotateSelected));
    private Button ExtractPage => Part<Button>(Ribbon, nameof(ExtractPage));
    private Button DeletePage => Part<Button>(Ribbon, nameof(DeletePage));

    private StatusBarView StatusBar => View<StatusBarView>(nameof(StatusBar));
    private Button PreviousButton => Part<Button>(StatusBar, nameof(PreviousButton));
    private TextBox PageBox => Part<TextBox>(StatusBar, nameof(PageBox));
    private Button PageCount => Part<Button>(StatusBar, nameof(PageCount));
    private Button NextButton => Part<Button>(StatusBar, nameof(NextButton));
    private Button ZoomOut => Part<Button>(StatusBar, nameof(ZoomOut));
    private Button ZoomLabel => Part<Button>(Ribbon, "RibbonZoom");
    private Button ZoomIn => Part<Button>(StatusBar, nameof(ZoomIn));
    private ToggleButton SingleLayout => Part<ToggleButton>(StatusBar, nameof(SingleLayout));
    private ToggleButton SplitToggle => Part<ToggleButton>(StatusBar, nameof(SplitToggle));
    private ToggleButton ContinuousButton => Part<ToggleButton>(StatusBar, nameof(ContinuousButton));
    private Button FitWidth => Part<Button>(StatusBar, nameof(FitWidth));
    private Button FitPage => Part<Button>(StatusBar, nameof(FitPage));
    private Button MoreButton => Part<Button>(StatusBar, nameof(MoreButton));
    private TextBlock ReaderStatus => Part<TextBlock>(StatusBar, nameof(ReaderStatus));
    private TextBlock Status => Part<TextBlock>(StatusBar, nameof(Status));

    private LeftNavigationRailView NavigationRail => View<LeftNavigationRailView>(nameof(NavigationRail));
    private ToggleButton ThumbRail => Part<ToggleButton>(NavigationRail, nameof(ThumbRail));
    private ToggleButton OutlineRail => Part<ToggleButton>(NavigationRail, nameof(OutlineRail));
    private ToggleButton BookmarkRail => Part<ToggleButton>(NavigationRail, nameof(BookmarkRail));
    private ToggleButton NotesRail => Part<ToggleButton>(NavigationRail, nameof(NotesRail));

    private ThumbnailDrawerView Sidebar => View<ThumbnailDrawerView>(nameof(Sidebar));
    private TextBlock DrawerTitle => Part<TextBlock>(Sidebar, nameof(DrawerTitle));
    private Button CloseDrawer => Part<Button>(Sidebar, nameof(CloseDrawer));
    private ListBox Thumbnails => Part<ListBox>(Sidebar, nameof(Thumbnails));
    private OutlineDrawerView OutlinePane => Part<OutlineDrawerView>(Sidebar, nameof(OutlinePane));
    private TreeView Outline => Part<TreeView>(OutlinePane, nameof(Outline));
    private Grid SearchPane => Part<Grid>(Sidebar, nameof(SearchPane));
    private TextBlock SearchStatus => Part<TextBlock>(Sidebar, nameof(SearchStatus));
    private ListBox SearchResults => Part<ListBox>(Sidebar, nameof(SearchResults));
    private Grid BookmarkContents => Part<Grid>(Sidebar, nameof(BookmarkContents));
    private Button ToggleBookmark => Part<Button>(Sidebar, nameof(ToggleBookmark));
    private ListBox BookmarkList => Part<ListBox>(Sidebar, nameof(BookmarkList));
    private ListBox NotesList => Part<ListBox>(Sidebar, nameof(NotesList));
    private TextBlock OutlineEmpty => Part<TextBlock>(OutlinePane, nameof(OutlineEmpty));
    private TextBlock DocumentMetadata => Part<TextBlock>(Sidebar, nameof(DocumentMetadata));

    private RightInspectorView FilterDrawer => View<RightInspectorView>(nameof(FilterDrawer));
    private ToggleButton InspectorDark => Part<ToggleButton>(FilterDrawer, nameof(InspectorDark));
    private WrapPanel InspectorPresets => Part<WrapPanel>(FilterDrawer, nameof(InspectorPresets));
    private TextBlock StrengthLabel => Part<TextBlock>(FilterDrawer, nameof(StrengthLabel));
    private Slider Strength => Part<Slider>(FilterDrawer, nameof(Strength));
    private TextBlock BrightnessLabel => Part<TextBlock>(FilterDrawer, nameof(BrightnessLabel));
    private Slider Brightness => Part<Slider>(FilterDrawer, nameof(Brightness));
    private TextBlock ContrastLabel => Part<TextBlock>(FilterDrawer, nameof(ContrastLabel));
    private Slider Contrast => Part<Slider>(FilterDrawer, nameof(Contrast));
    private TextBlock WarmthLabel => Part<TextBlock>(FilterDrawer, nameof(WarmthLabel));
    private Slider Warmth => Part<Slider>(FilterDrawer, nameof(Warmth));
    private TextBlock HueLabel => Part<TextBlock>(FilterDrawer, nameof(HueLabel));
    private Slider Hue => Part<Slider>(FilterDrawer, nameof(Hue));
    private TextBlock GrayscaleLabel => Part<TextBlock>(FilterDrawer, nameof(GrayscaleLabel));
    private Slider Grayscale => Part<Slider>(FilterDrawer, nameof(Grayscale));
    private Button SavePreset => Part<Button>(FilterDrawer, nameof(SavePreset));
    private TextBlock ToolInfo => Part<TextBlock>(FilterDrawer, nameof(ToolInfo));
    private StackPanel InkProperties => Part<StackPanel>(FilterDrawer, nameof(InkProperties));
    private WrapPanel InspectorSwatches => Part<WrapPanel>(FilterDrawer, nameof(InspectorSwatches));
    private TextBlock WidthLabel => Part<TextBlock>(FilterDrawer, nameof(WidthLabel));
    private Slider InkWidth => Part<Slider>(FilterDrawer, nameof(InkWidth));
    private TextBlock OpacityLabel => Part<TextBlock>(FilterDrawer, nameof(OpacityLabel));
    private Slider InkOpacity => Part<Slider>(FilterDrawer, nameof(InkOpacity));
    private Button InspectorExport => Part<Button>(FilterDrawer, nameof(InspectorExport));
    private Button CopyPage => Part<Button>(FilterDrawer, nameof(CopyPage));
    private Button Fullscreen => Part<Button>(FilterDrawer, nameof(Fullscreen));

    private PdfWorkspaceView WorkspaceView => View<PdfWorkspaceView>(nameof(WorkspaceView));
    private Grid ReadingGrid => Part<Grid>(WorkspaceView, nameof(ReadingGrid));
    private ReaderPane PrimaryPane => Part<ReaderPane>(WorkspaceView, nameof(PrimaryPane));
    private Grid SecondaryArea => Part<Grid>(WorkspaceView, nameof(SecondaryArea));
    private ComboBox SplitDocument => Part<ComboBox>(WorkspaceView, nameof(SplitDocument));
    private Button SplitPrevious => Part<Button>(WorkspaceView, nameof(SplitPrevious));
    private TextBlock SplitPageCount => Part<TextBlock>(WorkspaceView, nameof(SplitPageCount));
    private Button SplitNext => Part<Button>(WorkspaceView, nameof(SplitNext));
    private ReaderPane SecondaryPane => Part<ReaderPane>(WorkspaceView, nameof(SecondaryPane));
    private ListBox OrganizerPages => Part<ListBox>(WorkspaceView, nameof(OrganizerPages));
    private StackPanel EmptyState => Part<StackPanel>(WorkspaceView, nameof(EmptyState));
    private Button EmptyOpen => Part<Button>(WorkspaceView, nameof(EmptyOpen));
}
