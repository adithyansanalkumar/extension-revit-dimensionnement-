using System.Windows;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace DimAerau;

[Transaction(TransactionMode.Manual)]
public class OpenCommand : IExternalCommand
{
	public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
	{
		if (MainWindow.Current == null)
		{
			new MainWindow(data.Application).Show();
		}
		else
		{
			if (MainWindow.Current.WindowState == WindowState.Minimized)
			{
				MainWindow.Current.WindowState = WindowState.Normal;
			}
			MainWindow.Current.Activate();
		}
		return Result.Succeeded;
	}
}
