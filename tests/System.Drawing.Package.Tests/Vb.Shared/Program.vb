' Copyright (c) Ice Tea Group LLC.

Imports System
Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.IO

Namespace PackageScenarios

    ''' <summary>Draws with plain System.Drawing names, which must bind to SDM.</summary>
    Public Module Program

        Public Function Main() As Integer
            Using bitmap As New Bitmap(40, 20)
                Using g As Graphics = Graphics.FromImage(bitmap), font As New Font("Arial", 10)
                    g.Clear(Color.White)
                    g.FillRectangle(Brushes.Red, 0, 0, 10, 10)
                    g.DrawString("ok", font, Brushes.Black, 12, 2)
                End Using

                Using png As New MemoryStream()
                    bitmap.Save(png, ImageFormat.Png)
                    Dim assembly As String = GetType(Bitmap).Assembly.GetName().Name
                    Console.WriteLine($"Bitmap from {assembly}, {png.Length} bytes of PNG, red pixel {bitmap.GetPixel(5, 5).R}")
                    Return If(assembly = "System.Drawing.Managed" AndAlso bitmap.GetPixel(5, 5).R = 255, 0, 1)
                End Using
            End Using
        End Function

    End Module

End Namespace
