# Icon artwork

The `.ico` files in this folder are **original artwork of System.Drawing.Managed**. They were drawn from simple
geometric shapes (circles, rounded rectangles, polygons, Bézier curves; no fonts) by the generator
`tools/IconArt/Program.cs`, which renders them with SDM itself. They do not copy, trace or derive from the icons of
Windows, Wine, any icon theme or any other third party. The logo icon (`WinLogo.ico`) is a neutral diamond of four
teal panes, not a trademark.

Each file holds 16, 24, 32, 48 and 256 pixel images. The generator stores each image in the smaller of two exact
forms: a 32 bpp DIB with an AND mask, or a minimal 32 bpp RGBA PNG (no ancillary chunks; each filter type and a
per-row choice tried, deflated at the smallest size). Today every image is smaller as PNG, so all 100 images are PNG:
the 20 files take about 176 KB instead of 387 KB with DIBs at 16, 24 and 32 pixels. Both forms keep every pixel
(including the colour of transparent pixels); `tests/System.Drawing.Icons.Tests/IconArtworkTests.cs` checks the
`ToBitmap` pixels of every image against hashes of the first version. To regenerate them after changing a design
(then update those hashes for the designs you changed):

```bash
dotnet run --project tools/IconArt -c Release -- Resources/Icons
dotnet run --project tools/IconArt -c Release -- --sheet sheet.png   # contact sheet for review
```

They are embedded in the net8.0 to net11.0 library (`System.Drawing.Resources.Icons.<name>.ico`); net48 uses the Windows
icons through GDI+.

## Use

| Artwork | Used by |
|---|---|
| Information | `SystemIcons.Information`, `SystemIcons.Asterisk`, `StockIconId.Info` |
| Error | `SystemIcons.Error`, `SystemIcons.Hand`, `StockIconId.Error` |
| Warning | `SystemIcons.Warning`, `SystemIcons.Exclamation`, `StockIconId.Warning` |
| Question | `SystemIcons.Question`, `StockIconId.Help` |
| Shield | `SystemIcons.Shield`, `StockIconId.Shield` |
| Application | `SystemIcons.Application`, `StockIconId.Application`, `Software`; `Icon.ExtractAssociatedIcon` of a PE file without icons |
| WinLogo | `SystemIcons.WinLogo` |
| Document | `DocumentNoAssociation`, `DocumentWithAssociation`, `SlowFile`, `AutoList`, `Stack`, `AudioFiles`, `ImageFiles`, `VideoFiles`, `MixedFiles`, `Rename`, `ZipFile`; `Icon.ExtractAssociatedIcon` of other files |
| Folder | `Folder`, `FolderOpen`, `FolderBack`, `FolderFront`, `StuffedFolder`, `Share` |
| Drive | `Drive525`, `Drive35`, `DriveRemovable`, `DriveFixed`, `DriveRam`, `DriveUnknown`, `ClusteredDrive`, `MediaSmartMedia`, `MediaCompactFlash` |
| Disc | `DriveCD`, `DriveDVD`, `DriveHDDVD`, `DriveBD` and every `Media*` optical id |
| Printer | `Printer`, `PrinterNet`, `PrinterFax`, `PrinterFaxNet`, `PrinterFile` |
| Globe | `World`, `Internet`, `MyNetwork`, `NetworkConnect`, `DriveNet`, `DriveNetDisabled` |
| Computer | `Server`, `ServerShare`, `DesktopPC`, `MobilePC`, `DeviceCellPhone`, `DeviceCamera`, `DeviceVideoCamera`, `DeviceAudioPlayer` |
| Lock | `Lock`, `Key` |
| Search | `Find` |
| Settings | `Settings` |
| Users | `Users` |
| Trash | `Recycler`, `RecyclerFull`, `Delete` |
| Link | `Link`; the `StockIconOptions.LinkOverlay` arrow |
