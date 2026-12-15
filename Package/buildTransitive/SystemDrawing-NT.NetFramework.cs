// Copyright (c) Ice Tea Group LLC.

// Added by the SystemDrawing-NT package to .NET Framework C# projects (IceTeaGroup.SystemDrawing-NT.targets). The
// framework's System.Drawing.dll is referenced through the extern alias sdc, so that System.Drawing.* names bind to
// System.Drawing.Managed; these global using aliases bring back the types SDM uses from it (Point, Size, Color, ...)
// and the ones it does not define. Fully qualified names of these types (System.Drawing.Point) do not resolve: use the
// simple name, or sdc::System.Drawing.Point.
extern alias sdc;

global using Color = sdc::System.Drawing.Color;
global using ColorConverter = sdc::System.Drawing.ColorConverter;
global using ColorTranslator = sdc::System.Drawing.ColorTranslator;
global using KnownColor = sdc::System.Drawing.KnownColor;
global using Point = sdc::System.Drawing.Point;
global using PointConverter = sdc::System.Drawing.PointConverter;
global using PointF = sdc::System.Drawing.PointF;
global using Rectangle = sdc::System.Drawing.Rectangle;
global using RectangleConverter = sdc::System.Drawing.RectangleConverter;
global using RectangleF = sdc::System.Drawing.RectangleF;
global using Size = sdc::System.Drawing.Size;
global using SizeConverter = sdc::System.Drawing.SizeConverter;
global using SizeF = sdc::System.Drawing.SizeF;
global using SizeFConverter = sdc::System.Drawing.SizeFConverter;
global using SystemColors = sdc::System.Drawing.SystemColors;
global using CategoryNameCollection = sdc::System.Drawing.Design.CategoryNameCollection;
global using IPropertyValueUIService = sdc::System.Drawing.Design.IPropertyValueUIService;
global using IToolboxItemProvider = sdc::System.Drawing.Design.IToolboxItemProvider;
global using IToolboxService = sdc::System.Drawing.Design.IToolboxService;
global using IToolboxUser = sdc::System.Drawing.Design.IToolboxUser;
global using PaintValueEventArgs = sdc::System.Drawing.Design.PaintValueEventArgs;
global using PropertyValueUIHandler = sdc::System.Drawing.Design.PropertyValueUIHandler;
global using PropertyValueUIItem = sdc::System.Drawing.Design.PropertyValueUIItem;
global using PropertyValueUIItemInvokeHandler = sdc::System.Drawing.Design.PropertyValueUIItemInvokeHandler;
global using ToolboxComponentsCreatedEventArgs = sdc::System.Drawing.Design.ToolboxComponentsCreatedEventArgs;
global using ToolboxComponentsCreatedEventHandler = sdc::System.Drawing.Design.ToolboxComponentsCreatedEventHandler;
global using ToolboxComponentsCreatingEventArgs = sdc::System.Drawing.Design.ToolboxComponentsCreatingEventArgs;
global using ToolboxComponentsCreatingEventHandler = sdc::System.Drawing.Design.ToolboxComponentsCreatingEventHandler;
global using ToolboxItem = sdc::System.Drawing.Design.ToolboxItem;
global using ToolboxItemCollection = sdc::System.Drawing.Design.ToolboxItemCollection;
global using ToolboxItemCreatorCallback = sdc::System.Drawing.Design.ToolboxItemCreatorCallback;
global using UITypeEditor = sdc::System.Drawing.Design.UITypeEditor;
global using UITypeEditorEditStyle = sdc::System.Drawing.Design.UITypeEditorEditStyle;
