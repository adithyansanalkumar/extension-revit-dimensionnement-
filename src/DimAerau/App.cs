using System;
using System.IO;
using System.Reflection;
using System.Windows.Media.Imaging;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Events;

namespace DimAerau;

public class App : IExternalApplication
{
	private static readonly string Folder = Path.GetDirectoryName(typeof(App).Assembly.Location);

	public Result OnStartup(UIControlledApplication app)
	{
		AppDomain.CurrentDomain.AssemblyResolve += delegate(object s, ResolveEventArgs e)
		{
			string name = new AssemblyName(e.Name).Name;
			string text = Path.Combine(Folder, name + ".dll");
			return (!name.StartsWith("Microsoft.Web.WebView2", StringComparison.Ordinal) || !File.Exists(text)) ? null : Assembly.LoadFrom(text);
		};
		app.CreateRibbonTab("DIM Aérau");
		PushButton obj = (PushButton)app.CreateRibbonPanel("DIM Aérau", "Aéraulique").AddItem(new PushButtonData("DimAerau", "Dimensionner", typeof(App).Assembly.Location, typeof(OpenCommand).FullName));
		obj.ToolTip = "Calcule les pertes de charge et dimensionne les gaines.";
		obj.LargeImage = Icon("icon32.png");
		obj.Image = Icon("icon16.png");
		app.ViewActivated += delegate(object s, ViewActivatedEventArgs e)
		{
			MainWindow.Current?.OnViewActivated(e);
		};
		return Result.Succeeded;
	}

	public Result OnShutdown(UIControlledApplication app)
	{
		return Result.Succeeded;
	}

	private static BitmapImage Icon(string name)
	{
		BitmapImage bitmapImage = new BitmapImage();
		bitmapImage.BeginInit();
		bitmapImage.StreamSource = Resource(name);
		bitmapImage.EndInit();
		return bitmapImage;
	}

	internal static Stream Resource(string name)
	{
		return typeof(App).Assembly.GetManifestResourceStream(name);
	}
}
