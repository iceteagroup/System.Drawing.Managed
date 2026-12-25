// Copyright (c) Ice Tea Group LLC.

#if NETFRAMEWORK
// The structs of the framework's System.Drawing.dll, which SDM shares; its classes are SDM's.
extern alias sdc;

global using Color = sdc::System.Drawing.Color;
global using Point = sdc::System.Drawing.Point;
global using PointF = sdc::System.Drawing.PointF;
global using Rectangle = sdc::System.Drawing.Rectangle;
global using Size = sdc::System.Drawing.Size;
#endif
