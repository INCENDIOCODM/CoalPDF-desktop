<p align="center">
  <img src="src/CoalPDF.Desktop/Assets/CoalPDF.png" width="112" height="112" alt="CoalPDF app icon">
</p>

<h1 align="center">CoalPDF</h1>

<p align="center"><strong>A desktop PDF reader for focused reading.</strong><br>Adjust the page to the light around you, mark up documents, and keep your place across sessions.</p>

<p align="center">
  <a href="https://github.com/INCENDIOCODM/CoalPDF-desktop/releases/latest"><strong>Download</strong></a> ·
  <a href="#features">Features</a> ·
  <a href="#screenshots">Screenshots</a> ·
  <a href="#build-and-run">Build from source</a>
</p>

<p align="center">
  <a href="https://github.com/INCENDIOCODM/CoalPDF-desktop/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/INCENDIOCODM/CoalPDF-desktop?style=flat-square"></a>
  <a href="https://github.com/INCENDIOCODM/CoalPDF-desktop/releases"><img alt="Total GitHub release downloads" src="https://img.shields.io/github/downloads/INCENDIOCODM/CoalPDF-desktop/total?style=flat-square"></a>
  <a href="https://github.com/INCENDIOCODM/CoalPDF-desktop/stargazers"><img alt="GitHub stars" src="https://img.shields.io/github/stars/INCENDIOCODM/CoalPDF-desktop?style=flat-square"></a>
  <a href="LICENSE"><img alt="GNU GPL v3" src="https://img.shields.io/badge/license-GPL--3.0-blue?style=flat-square"></a>
</p>

## Screenshots

<picture>
  <source media="(prefers-color-scheme: light)" srcset="docs/screenshots/reading-light.png">
  <img src="docs/screenshots/reading-dark.png" alt="CoalPDF showing a PDF page, page thumbnails, and the reading color controls">
</picture>

*The reader changes the document palette independently of the app theme.*

<details>
<summary><strong>View the Page Organizer</strong></summary>

![CoalPDF Page Organizer showing thumbnails and tools for rearranging and exporting PDF pages](docs/screenshots/page-organizer.png)

</details>

## Features

| Feature | What you can do |
| --- | --- |
| **Reading themes** | Switch between Smart Dark, tinted paper, and original colors. Adjust hue, brightness, warmth, contrast, and image preservation. |
| **Workspace** | Read in single, continuous, book, or split view. Restore tabs, reading positions, and bookmarks. |
| **Search and navigation** | Search document text, jump through the outline, and browse thumbnails. |
| **Annotations** | Highlight text, draw, and add notes. Export a flattened copy when you want to share your markup. |
| **Page Organizer** | Reorder, rotate, extract, duplicate, delete, and merge pages. |
| **Desktop builds** | Run on Windows, macOS, and Linux with monitor-aware PDF rendering. |

## Install CoalPDF

Download the installer for your platform from the [latest GitHub release](https://github.com/INCENDIOCODM/CoalPDF-desktop/releases/latest).

- **Windows** — Run the `-Velopack-Setup.exe` for x64 or ARM64 to enable in-app updates. The legacy `-setup.exe` remains available for manual upgrades. Both install CoalPDF for your account. Uninstall from **Settings → Apps → Installed apps**.
- **Debian or Ubuntu** — Install the matching `.deb` with `sudo apt install ./CoalPDF-linux-x64.deb` on x64 or `sudo apt install ./CoalPDF-linux-arm64.deb` on ARM64. Open CoalPDF from the app menu. Remove it with `sudo apt remove coalpdf`.
- **macOS** — Open the `.dmg` for Apple silicon or Intel and drag **CoalPDF** into **Applications**. Move it to the Trash to remove it.

Windows installers are unsigned. macOS app bundles are ad hoc signed and distributed without Apple notarization. Your operating system may flag an unrecognized publisher.

## Release downloads

The **CoalPDF release** workflow runs on pushes to `main`, pushed tags, and manual runs from the **Actions** tab. It restores, builds, and tests on Linux x64, Apple silicon macOS, and Windows x64 before publishing. It uploads each package as an Actions artifact and attaches all packages to a [GitHub release](https://github.com/INCENDIOCODM/CoalPDF-desktop/releases). Tag runs use the pushed or selected tag. Branch runs publish `build-<commit SHA>` prereleases. Stable tags also publish Velopack packages and per-target update feeds.

| Platform | Installer | Alternative archive |
| --- | --- | --- |
| Linux x64 | `CoalPDF-linux-x64.deb` | `CoalPDF-linux-x64.tar.gz` |
| Linux ARM64 | `CoalPDF-linux-arm64.deb` | `CoalPDF-linux-arm64.tar.gz` |
| macOS Apple silicon | `CoalPDF-osx-arm64.dmg` | `CoalPDF-osx-arm64.tar.gz` |
| macOS Intel | `CoalPDF-osx-x64.dmg` | `CoalPDF-osx-x64.tar.gz` |
| Windows x64 | `CoalPDF-win-x64-setup.exe` | `CoalPDF-win-x64.zip` |
| Windows ARM64 | `CoalPDF-win-arm64-setup.exe` | `CoalPDF-win-arm64.zip` |
| Windows x64 portable | — | `CoalPDF-Desktop-win-x64-portable.zip` |

Actions archives use the package name without its extension. Installer artifacts use `CoalPDF-<RID>-installer`. Actions artifacts are retained for seven days. Release packages are self-contained and include the .NET runtime, PDFium, SkiaSharp, and the required Avalonia runtime assets. The packaging jobs check the target architecture of the app executable and native libraries. Linux ARM64, macOS Intel, and Windows ARM64 are cross-published on the corresponding operating system.

For the archive option, extract it and run `CoalPDF` in its extracted folder on Linux or macOS, or `CoalPDF.exe` on Windows. Keep the other files alongside the executable in standard packages. The Windows x64 portable ZIP contains only `CoalPDF.exe`, which extracts its bundled native libraries when it runs.

## Updates

In a Velopack-managed Windows install, CoalPDF checks GitHub Releases shortly after startup and every four hours while it is open. **Settings → Check for updates** and the command palette offer a manual check, independent preferences for checking and downloading, and the last check time.

A downloaded update adds **Restart to update** to the status bar. CoalPDF saves your reading session and lets Velopack apply the update after the app exits normally. Finish active dialogs and save any organized-page drafts before restarting. A normal close applies a ready update without reopening CoalPDF.

| Target | Velopack download |
| --- | --- |
| Windows x64 | `CoalPDF-win-x64-Velopack-Setup.exe` |
| Windows ARM64 | `CoalPDF-win-arm64-Velopack-Setup.exe` |
| macOS Apple silicon / Intel | `CoalPDF-osx-arm64-Setup.pkg` / `CoalPDF-osx-x64-Setup.pkg` |
| Linux x64 / ARM64 | `CoalPDF-linux-x64.AppImage` / `CoalPDF-linux-arm64.AppImage` |

Velopack reports its Linux AppImages and macOS bundles as portable. Replace those downloads manually, as with Debian, disk image, legacy Windows, and standalone archive builds. The `releases.<RID>.json` files and `.nupkg` packages serve as the update feed. A tagged build creates a delta when a compatible earlier full package is available. The first Velopack release supplies full packages.

The update source defaults to the CoalPDF GitHub repository. Set `COALPDF_UPDATE_REPOSITORY` to a GitHub HTTPS URL or `owner/repository` to point a build at a different feed. A private feed requires a user-provided, read-only GitHub token in `COALPDF_UPDATE_GITHUB_TOKEN`. CoalPDF reads it from the process environment and never stores it in settings.

## Workspace and navigation

- Open or drop multiple PDFs, open files from **Recent**, and unlock password-protected PDFs when prompted. Reorder tabs by dragging, close a tab with middle-click, or reopen the last closed tab at its previous page. CoalPDF restores open files and their page positions at startup. PDF passwords stay in memory for the current session.
- Switch between **Read & View**, **Annotate & Ink**, and **Page Organizer**. The title bar includes global search, the command palette, a shortcut guide, **Theme Studio**, and the inspector toggle. Resize the navigation drawer and inspector by dragging their splitters or double-click a splitter to reset its width.
- Browse page thumbnails, navigate the document outline, bookmark pages, and revisit comments or notes from the left rail. The outline supports nested PDF bookmarks and can build a fallback from headings in the text layer. Filter the outline, bookmarks, and notes using their drawer search fields.
- Search text from the title bar. Select a result to jump to its highlighted match, or press **Enter** in the search box to cycle through results. Hover over internal PDF links to see their destination. Use the page field or the command palette with an entry such as `:42` to jump directly. Use keyboard or mouse Back and Forward to return to previous reading positions.
- Click the page count for dimensions, word counts, embedded font counts, progress, and an estimated time remaining. Use **Document metadata and fonts** in the inspector for document details and the fonts found in its text layer.

## Reading controls

- Use **Single** for page-by-page reading, **Continuous** for smooth scrolling, **Book** for two-page spreads with an optional standalone cover, and **Split** to compare pages or documents side by side. **Sync** keeps split panes at the same relative scroll position.
- Zoom with the ribbon, status-bar slider, keyboard, or Ctrl+scroll on a trackpad or mouse wheel. Choose **Fit page**, **Fit width**, or **Actual size**. Drag with **Hand Pan**, hold **Space** while dragging, or use the middle mouse button. Double-click a text column to zoom in and double-click again to return.
- Visible pages rerender at a resolution based on their displayed size and the monitor scale. Detailed rasters range up to 384 DPI. After a zoom gesture settles, PDFium renders the new detail and Skia draws it directly to pixel-aligned page bounds.
- Rotate pages or trim whitespace in the viewer. Use the reading ruler to follow a line, adjust its height and opacity, or fix it at a position with the arrow keys. Hold **Alt** over the page for a 2.5× magnifier.
- Change auto-scroll speed from the status bar or with the arrow keys while auto-scroll is active. Use **Focus** for a 25-minute timer and session statistics, including pages viewed and time spent reading.
- Enter distraction-free full screen or start a presentation. In presentation mode, advance pages with the arrow keys, Page Up or Page Down, Space, Home, and End. Hold the left mouse button for a fading red laser trail or hold **Shift** for blue.

## Themes and PDF filters

- **Theme Studio** changes the app chrome independently of the document. Choose Adobe Spectrum Dark, Adobe Spectrum Light, Midnight Graphite, Warm Paper Sepia, or Nordic Slate Blue. Settings can make the app theme toggle the PDF's Smart Dark mode.
- **Smart Dark** inverts neutral tones while protecting saturated colors. Adjust invert strength, brightness, contrast, warmth or sepia, grayscale, and image preservation. Use **Hue** to rotate PDF colors from −180° to +180° with a live degree readout. Change the paper and text tints using color swatches or hex values.
- Switch PDF presets from the ribbon or inspector. Built-in presets include AMOLED, Slate, Nordic, Sepia, Amber, Forest, Mocha, Solarized, E-Ink, and Original. Each preset applies its own paper and text colors and grading settings. Save custom presets, including hue, for reuse. The dark, sepia, and original reading options draw inspiration from [Lunarequest/NightPDF](https://github.com/Lunarequest/NightPDF).

## Annotations, study tools, and PDF export

- Select text to copy it or use the floating toolbar to highlight in four colors, underline, strike through, or add a note. **Cite** copies the selection with its filename and page. **Define** opens a dictionary lookup in your browser.
- In **Annotate & Ink**, use the pen, freehand highlighter, text highlights, text boxes, sticky notes, rectangles, ellipses, arrows, or stamps. Adjust the ink color, thickness, and opacity. Click an existing note to edit it, use the eraser to remove markup, or undo and redo changes.
- CoalPDF saves notes and markup in a `document.pdf.coalpdf.json` file next to the PDF. Use **Copy page text** for a full page, export study notes to Markdown, or export a study deck as Markdown Q&A or CSV.
- CoalPDF can read NightPDF settings and `.nightpdf.json` annotation sidecars. It writes subsequent changes to the CoalPDF settings and sidecar paths.
- In **Page Organizer**, drag page cards to reorder them. Ctrl-click to select individual pages or Shift-click to select a range. You can select all, rotate, duplicate, extract, delete, or merge pages and save a separate PDF copy. The organized preview stays in the tab until you save or close it.
- **Save organized copy** retains the PDF content layer. **Export flattened PDF** creates a separate 144 DPI PDF with visible annotations and rotations baked in. It uses the original PDF colors and rasterizes the selectable text layer.

## Keyboard and mouse shortcuts

| Shortcut | Action |
| --- | --- |
| Ctrl+O / Ctrl+W / Ctrl+Tab | Open PDFs, close the current tab, or switch tabs |
| Ctrl+Shift+T / middle-click a tab | Reopen a closed tab or close the clicked tab |
| Ctrl+F / Enter in search | Find text or cycle through results |
| Ctrl+K or Ctrl+Shift+P | Open the command palette |
| Alt+Left / Alt+Right or mouse Back / Forward | Revisit reading positions |
| Ctrl+Plus / Ctrl+Minus / Ctrl+0 | Zoom in, zoom out, or reset zoom |
| Ctrl+wheel / Shift+wheel | Zoom toward the pointer or scroll horizontally |
| Space+drag / middle-button drag | Pan the page |
| Ctrl+I / hold Alt | Toggle Smart Dark or magnify the page |
| Alt+R / Alt+S | Toggle the reading ruler or auto-scroll |
| Up / Down | Move the active reading ruler or adjust active auto-scroll speed |
| Ctrl+C | Copy selected text |
| Ctrl+Z / Ctrl+Y or Ctrl+Shift+Z | Undo or redo annotation edits |
| F5 / F11 / Esc | Start or stop presentation, toggle full screen, or return to the reader |

## Build and run

Install the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0). On Linux, run from a graphical session with Avalonia's desktop libraries available. On Debian or Ubuntu, a minimal setup may need `libx11-6`, `libice6`, `libsm6`, `libfontconfig1` and `libgl1`. PDFium and Skia native binaries come from NuGet. Set `COALPDF_SOFTWARE_RENDERING=1` before launching on Linux if you need to force software rendering.

From the repository root on Windows (PowerShell), Linux, or macOS:

```sh
dotnet restore
dotnet build
dotnet test
dotnet run --project src/CoalPDF.Desktop -- -p 5 "document.pdf"
```

Leave off the arguments to start the reader normally. Use one-based page numbers with `-p` or `--page` before a filename. Pass multiple filenames to open separate tabs. Use `--theme "Solarized Dark"` to apply a PDF preset at startup.

From an extracted publish folder, run `./CoalPDF -p 5 "document.pdf"` on Linux or macOS, or `.\CoalPDF.exe -p 5 "document.pdf"` in PowerShell. The Debian package also installs the `coalpdf` command.

## Architecture

```text
CoalPDF.sln
src/
  CoalPDF.Core/
    Models/             PDF metadata, page geometry, annotations, themes
    Rendering/          Color math, Skia shader, ink drawing, scroll physics
    Services/           PDFium rendering, PdfPig search and page organization, JSON storage
  CoalPDF.Desktop/
    Assets/             App icon and vector geometry
    Controls/           Page canvas, reader pane, smooth scroll controller
    Styles/             Studio palette and control styles
    ViewModels/         Workspace, document tabs, filters, annotation tools
    Views/
      Chrome/           Title and tabs, mode ribbon, status bar
      Sidebars/         Navigation rail, thumbnail drawer, inspector
      Viewport/         PDF workspace and split pane
tests/
  CoalPDF.Core.Tests/
    Rendering/          Shader, color math, scrolling, rotation
    Services/           Search, PDF output, settings, annotation storage
packaging/              Windows setup, Debian packages, macOS disk images
.github/workflows/      Cross-platform verification and releases
```

The Avalonia canvas applies a runtime Skia filter in linear RGB and Oklab to the current page raster and draws selections, search matches, and annotations in separate passes. The scroll controller follows Avalonia's animation clock. Avalonia can use hardware acceleration on Windows, Linux, and macOS when a supported backend is available.

PDFtoImage 5.2.1 uses the SkiaSharp 3.x line shared by Avalonia 12.2.1.

## License

CoalPDF is licensed under the [GNU General Public License, version 3](LICENSE). The source for each version is available from its [GitHub release](https://github.com/INCENDIOCODM/CoalPDF-desktop/releases).

## Release download graph

![Bar chart of GitHub release asset downloads for Windows, macOS, Linux, updater packages, updater feeds, and other assets](docs/stats/release-downloads.png)

This snapshot counts GitHub release asset downloads, including automatic updater requests. The download badge above shows the current total. [View downloads](https://github.com/INCENDIOCODM/CoalPDF-desktop/releases)

## Star history

<a href="https://www.star-history.com/#INCENDIOCODM/CoalPDF-desktop&Date">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="https://api.star-history.com/svg?repos=INCENDIOCODM/CoalPDF-desktop&amp;type=Date&amp;theme=dark">
    <source media="(prefers-color-scheme: light)" srcset="https://api.star-history.com/svg?repos=INCENDIOCODM/CoalPDF-desktop&amp;type=Date">
    <img alt="Star history for CoalPDF" src="https://api.star-history.com/svg?repos=INCENDIOCODM/CoalPDF-desktop&amp;type=Date">
  </picture>
</a>
