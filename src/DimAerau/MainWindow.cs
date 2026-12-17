using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.Exceptions;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Events;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Microsoft.Win32;

namespace DimAerau;

public class MainWindow : Window
{
	internal static MainWindow Current;

	private static readonly string Data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DimAerau");

	private readonly WebView2 _web = new WebView2();

	private readonly Dispatcher _revit = new Dispatcher();

	private string _docKey;

	private const string Filter = "Calcul DIM Aérau (*.dimaerau)|*.dimaerau";

	public MainWindow(UIApplication app)
	{
		base.Title = "DIM Aérau";
		base.Icon = new PngBitmapDecoder(App.Resource("icon32.png"), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
		base.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(9, 20, 35));
		base.Width = Math.Min(1480.0, SystemParameters.WorkArea.Width);
		base.Height = Math.Min(940.0, SystemParameters.WorkArea.Height);
		base.MinWidth = 760.0;
		base.MinHeight = 520.0;
		base.ResizeMode = ResizeMode.CanResize;
		base.WindowStartupLocation = WindowStartupLocation.CenterScreen;
		WindowInteropHelper helper = new WindowInteropHelper(this)
		{
			Owner = app.MainWindowHandle
		};
		base.Content = _web;
		Current = this;
		base.SourceInitialized += delegate
		{
			int value = 1;
			try
			{
				DwmSetWindowAttribute(helper.Handle, 20, ref value, 4);
			}
			catch (Exception)
			{
			}
		};
		base.Loaded += async delegate
		{
			_ = 1;
			try
			{
				string userDataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DimAerau", "WebView2");
				_web.DefaultBackgroundColor = System.Drawing.Color.FromArgb(9, 20, 35);
				WebView2 web = _web;
				await web.EnsureCoreWebView2Async(await CoreWebView2Environment.CreateAsync(null, userDataFolder));
				CoreWebView2Settings settings = _web.CoreWebView2.Settings;
				settings.AreDevToolsEnabled = false;
				settings.AreDefaultContextMenusEnabled = false;
				settings.AreBrowserAcceleratorKeysEnabled = false;
				settings.IsStatusBarEnabled = false;
				_web.CoreWebView2.WebMessageReceived += delegate(object o, CoreWebView2WebMessageReceivedEventArgs m)
				{
					OnMessage(m.TryGetWebMessageAsString());
				};
				_web.CoreWebView2.NavigationStarting += delegate(object o, CoreWebView2NavigationStartingEventArgs n)
				{
					if (!n.Uri.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase))
					{
						return;
					}
					n.Cancel = true;
					try
					{
						Process.Start(new ProcessStartInfo(n.Uri)
						{
							UseShellExecute = true
						});
					}
					catch (Exception)
					{
					}
				};
				using StreamReader streamReader = new StreamReader(App.Resource("ui.html"), Encoding.UTF8);
				_web.NavigateToString(streamReader.ReadToEnd());
			}
			catch (Exception ex)
			{
				TaskDialog.Show("DIM Aérau", "La fenêtre ne peut pas s'ouvrir. Installe « Microsoft Edge WebView2 Runtime », puis recommence.\n\n" + ex.Message);
				Close();
			}
		};
		base.Closed += delegate
		{
			Current = null;
			_web.Dispose();
		};
	}

	[DllImport("dwmapi.dll")]
	private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

	private void Post(string json)
	{
		_web.CoreWebView2?.PostWebMessageAsString(json);
	}

	private void Reply(string id, object data)
	{
		if (Current == this)
		{
			Post("{\"id\":" + Json.Write(id) + ",\"data\":" + Json.Write(data) + "}");
		}
	}

	private void Fail(string id, string error)
	{
		if (Current == this)
		{
			Post("{\"id\":" + Json.Write(id) + ",\"error\":" + Json.Write(error) + "}");
		}
	}

	private void OnMessage(string json)
	{
		Request q = Json.Read<Request>(json);
		switch (q.cmd)
		{
		case "state":
			Guard(q, delegate
			{
				Directory.CreateDirectory(Data);
				File.WriteAllText(StateFile(q.key), q.text, Encoding.UTF8);
				return true;
			});
			return;
		case "save":
			Guard(q, () => Save(q.text));
			return;
		case "open":
			Guard(q, OpenFile);
			return;
		}
		_revit.Run(delegate(UIApplication app)
		{
			Guard(q, () => InRevit(app, q));
		});
	}

	private void Guard(Request q, Func<object> work)
	{
		try
		{
			Reply(q.id, work());
		}
		catch (Autodesk.Revit.Exceptions.OperationCanceledException)
		{
			Fail(q.id, "");
		}
		catch (Exception ex2)
		{
			Fail(q.id, ex2.Message);
		}
	}

	private object InRevit(UIApplication app, Request q)
	{
		UIDocument uIDocument = app.ActiveUIDocument ?? throw new System.InvalidOperationException("Aucune maquette ouverte dans Revit.");
		Document document = uIDocument.Document;
		if (document.IsFamilyDocument)
		{
			throw new System.InvalidOperationException("Ouvre un projet, pas une famille.");
		}
		switch (q.cmd)
		{
		case "init":
			return Info(app, document);
		case "systems":
			return Reseau.Systems(document);
		case "load":
			if (q.path == 0)
			{
				return Reseau.Load(document, q.sys, null);
			}
			if (q.path == 2)
			{
				return Reseau.LoadSelection(document, uIDocument.Selection.GetElementIds());
			}
			Hide();
			try
			{
				return Reseau.LoadTerminal(uIDocument);
			}
			finally
			{
				Show();
				Activate();
			}
		case "show":
			return Sections.Show(uIDocument, q.ids);
		case "link":
			return Sections.Link(document, uIDocument.Selection.GetElementIds());
		case "sizes":
			return Sections.Read(document, q.ids);
		case "apply":
			return Sections.Apply(document, q.items);
		default:
			throw new System.InvalidOperationException("Commande inconnue : " + q.cmd);
		}
	}

	private DocInfo Info(UIApplication app, Document doc)
	{
		_docKey = Key(doc);
		string path = StateFile(_docKey);
		return new DocInfo
		{
			version = app.Application.VersionNumber,
			title = doc.Title,
			key = _docKey,
			project = (doc.ProjectInformation?.Name ?? ""),
			types = Reseau.UsedTypes(doc),
			round = Reseau.Market(doc, DuctShape.Round),
			rect = Reseau.Market(doc, DuctShape.Rectangular),
			state = (File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : null)
		};
	}

	internal void OnViewActivated(ViewActivatedEventArgs e)
	{
		if (_docKey != null && e.Document != null && !e.Document.IsFamilyDocument && !(Key(e.Document) == _docKey))
		{
			Post("{\"event\":\"doc\"}");
		}
	}

	private static string Key(Document doc)
	{
		using SHA1 sHA = SHA1.Create();
		return string.Concat(from x in sHA.ComputeHash(Encoding.UTF8.GetBytes(string.IsNullOrEmpty(doc.PathName) ? doc.Title : doc.PathName.ToLowerInvariant()))
			select x.ToString("x2"));
	}

	private static string StateFile(string key)
	{
		if (string.IsNullOrEmpty(key) || !key.All(Uri.IsHexDigit))
		{
			throw new System.ArgumentException("Clé de maquette invalide.");
		}
		return Path.Combine(Data, key + ".json");
	}

	private object Save(string text)
	{
		SaveFileDialog saveFileDialog = new SaveFileDialog
		{
			Filter = "Calcul DIM Aérau (*.dimaerau)|*.dimaerau",
			FileName = "Calcul"
		};
		if (saveFileDialog.ShowDialog(this) != true)
		{
			return null;
		}
		File.WriteAllText(saveFileDialog.FileName, text, Encoding.UTF8);
		return Path.GetFileName(saveFileDialog.FileName);
	}

	private object OpenFile()
	{
		OpenFileDialog openFileDialog = new OpenFileDialog
		{
			Filter = "Calcul DIM Aérau (*.dimaerau)|*.dimaerau"
		};
		if (openFileDialog.ShowDialog(this) != true)
		{
			return null;
		}
		return File.ReadAllText(openFileDialog.FileName, Encoding.UTF8);
	}
}
