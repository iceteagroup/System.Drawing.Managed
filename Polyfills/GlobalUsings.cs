// Copyright (c) Ice Tea Group LLC.

// On .NET Framework the drawing structs live in System.Drawing.dll, next to GDI+, and WinForms uses them from there.
// SDM references that assembly through the sdc alias (its classes would clash with SDM's) and uses its structs as
// its own, as .NET does with System.Drawing.Primitives, so a Point or a Color passes between SDM and WinForms unchanged.
extern alias sdc;

global using Color = sdc::System.Drawing.Color;
global using ColorTranslator = sdc::System.Drawing.ColorTranslator;
global using KnownColor = sdc::System.Drawing.KnownColor;
global using MethodImplOptions = System.Runtime.CompilerServices.MethodImplOptionsPolyfill;
global using Point = sdc::System.Drawing.Point;
global using PointF = sdc::System.Drawing.PointF;
global using Rectangle = sdc::System.Drawing.Rectangle;
global using RectangleF = sdc::System.Drawing.RectangleF;
global using Size = sdc::System.Drawing.Size;
global using SizeF = sdc::System.Drawing.SizeF;
global using SystemColors = sdc::System.Drawing.SystemColors;
