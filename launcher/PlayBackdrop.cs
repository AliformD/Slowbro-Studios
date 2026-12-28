using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal sealed class PlayBackdrop : FrameworkElement
{
	private readonly BitmapSource image;

	private readonly Color tint;

	public PlayBackdrop(BitmapSource source)
	{
		image = source;
		IsHitTestVisible = false;
		RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
		FormatConvertedBitmap formatConvertedBitmap = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0.0);
		byte[] array = new byte[4];
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		for (int i = 1; i <= 5; i++)
		{
			for (int j = 1; j <= 8; j++)
			{
				formatConvertedBitmap.CopyPixels(new Int32Rect(source.PixelWidth * j / 9, source.PixelHeight * i / 6, 1, 1), array, 4, 0);
				num += array[2];
				num2 += array[1];
				num3 += array[0];
			}
		}
		tint = Color.FromRgb((byte)(num / 55), (byte)(num2 / 55), (byte)(num3 / 55));
	}

	internal static Rect Bounds(Size screen, int width, int height, double dpi)
	{
		double num = Math.Min(Math.Max(screen.Width / (double)width, screen.Height / (double)height), 1.16 / dpi);
		double num2 = (double)width * num;
		double num3 = (double)height * num;
		return new Rect((screen.Width - num2) * 0.5, (screen.Height - num3) * ((num3 < screen.Height) ? 0.39 : 0.5), num2, num3);
	}

	private static LinearGradientBrush Edge(double angle, double amount)
	{
		return new LinearGradientBrush(Colors.Transparent, Colors.Transparent, angle)
		{
			GradientStops = 
			{
				new GradientStop(Colors.White, amount),
				new GradientStop(Colors.White, 1.0 - amount)
			}
		};
	}

	protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
	{
		base.OnDpiChanged(oldDpi, newDpi);
		InvalidateVisual();
	}

	protected override void OnRender(DrawingContext dc)
	{
		Size renderSize = RenderSize;
		if (renderSize.Width < 1.0 || renderSize.Height < 1.0)
		{
			return;
		}
		Rect rect = new Rect(renderSize);
		Rect rect2 = Bounds(renderSize, image.PixelWidth, image.PixelHeight, VisualTreeHelper.GetDpi(this).DpiScaleX);
		dc.PushClip(new RectangleGeometry(rect));
		bool flag = rect2.X > 0.5;
		bool flag2 = rect2.Y > 0.5;
		if (flag | flag2)
		{
			RadialGradientBrush brush = new RadialGradientBrush(tint, Color.FromRgb(16, 20, 32))
			{
				Center = new Point(0.5, 0.42),
				GradientOrigin = new Point(0.5, 0.42),
				RadiusX = 0.68,
				RadiusY = 0.72
			};
			dc.DrawRectangle(brush, null, rect);
			Pen pen = new Pen(new SolidColorBrush(Color.FromArgb(17, 209, 236, byte.MaxValue)), 1.0);
			for (int i = 0; i < 12; i++)
			{
				double num = renderSize.Width * 0.035 * (double)i;
				dc.DrawLine(pen, new Point(num, 0.0), new Point(num - renderSize.Width * 0.24, renderSize.Height));
				dc.DrawLine(pen, new Point(renderSize.Width - num, 0.0), new Point(renderSize.Width - num + renderSize.Width * 0.24, renderSize.Height));
			}
		}
		if (rect2.Width < renderSize.Width * 0.56 && rect2.Height < renderSize.Height * 0.65)
		{
			double num2 = rect2.X + rect2.Width / 2.0;
			double num3 = rect2.Y + rect2.Height / 2.0;
			Color color = Color.FromRgb((byte)Math.Min(255, 75 + tint.R * 2), (byte)Math.Min(255, 75 + tint.G * 2), (byte)Math.Min(255, 75 + tint.B * 2));
			for (int j = 0; j < 38; j++)
			{
				double num4 = (double)j / 37.0;
				Color color2 = color;
				color2.A = (byte)(18.0 + 50.0 * Math.Sin(num4 * Math.PI));
				Pen pen2 = new Pen(new SolidColorBrush(color2), 1.0);
				StreamGeometry streamGeometry = new StreamGeometry();
				using (StreamGeometryContext streamGeometryContext = streamGeometry.Open())
				{
					streamGeometryContext.BeginFigure(new Point(-1.0, num3 + renderSize.Height * (0.12 - 0.26 * num4)), isFilled: false, isClosed: false);
					streamGeometryContext.BezierTo(new Point(num2 * 0.5, num3 + renderSize.Height * (0.55 - 0.55 * num4)), new Point(num2 * 0.55, num3 - renderSize.Height * (0.58 - 0.75 * num4)), new Point(num2, num3), isStroked: true, isSmoothJoin: false);
					streamGeometryContext.BezierTo(new Point(num2 * 1.45, num3 + renderSize.Height * (0.58 - 0.75 * num4)), new Point(num2 * 1.5, num3 - renderSize.Height * (0.55 - 0.55 * num4)), new Point(renderSize.Width + 1.0, num3 - renderSize.Height * (0.12 - 0.26 * num4)), isStroked: true, isSmoothJoin: false);
				}
				dc.DrawGeometry(null, pen2, streamGeometry);
			}
			for (int num5 = 2; num5 >= 1; num5--)
			{
				Rect rectangle = rect2;
				rectangle.Inflate(num5 * 8, num5 * 8);
				dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(80, 10, 14, 19)), new Pen(new SolidColorBrush(Color.FromArgb(56, color.R, color.G, color.B)), 1.0), rectangle, 19 + num5 * 7, 19 + num5 * 7);
			}
			dc.DrawRoundedRectangle(new ImageBrush(image)
			{
				Stretch = Stretch.Fill
			}, new Pen(new SolidColorBrush(Color.FromArgb(95, byte.MaxValue, byte.MaxValue, byte.MaxValue)), 1.0), rect2, 18.0, 18.0);
			dc.Pop();
		}
		else
		{
			if (flag)
			{
				dc.PushOpacityMask(Edge(0.0, Math.Clamp(rect2.X / rect2.Width, 0.015, 0.12)));
			}
			if (flag2)
			{
				dc.PushOpacityMask(Edge(90.0, Math.Clamp(rect2.Y / rect2.Height, 0.015, 0.15)));
			}
			dc.DrawImage(image, rect2);
			if (flag2)
			{
				dc.Pop();
			}
			if (flag)
			{
				dc.Pop();
			}
			dc.Pop();
		}
	}
}
