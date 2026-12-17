using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.Exceptions;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;

namespace DimAerau;

internal static class Reseau
{
	private class Node
	{
		public Element El;

		public Node Parent;

		public Connector In;

		public Connector ParentOut;

		public int Depth;

		public bool Leaf = true;
	}

	private class TerminalFilter : ISelectionFilter
	{
		public bool AllowElement(Element e)
		{
			return Is(e, BuiltInCategory.OST_DuctTerminal);
		}

		public bool AllowReference(Reference r, XYZ p)
		{
			return false;
		}
	}

	private class Part
	{
		public Row Row;

		public bool Cut;

		public List<string> Ids = new List<string>();

		public List<string> Joints = new List<string>();

		public List<string> Gear = new List<string>();

		public List<string> Elbows = new List<string>();
	}

	internal const double Clear = 125.0 / 381.0;

	private const double Mm = 304.8;

	private const double M = 0.3048;

	private const double M3h = 101.94064773120002;

	public static string[] UsedTypes(Document doc)
	{
		return (from x in (from e in new FilteredElementCollector(doc).OfClass(typeof(MEPCurve)).Where(IsDuct)
				select e.Name).Distinct()
			orderby x
			select x).ToArray();
	}

	public static double[] Market(Document doc, DuctShape shape)
	{
		return (from x in (from s in (from kv in DuctSizeSettings.GetDuctSizeSettings(doc)
					where kv.Key == shape
					select kv).SelectMany((KeyValuePair<DuctShape, DuctSizes> kv) => kv.Value)
				where s.UsedInSizeLists
				select Math.Round(s.NominalDiameter * 304.8, 1)).Distinct()
			orderby x
			select x).ToArray();
	}

	public static bool IsDuct(Element e)
	{
		if (!(e is Duct))
		{
			return e is FlexDuct;
		}
		return true;
	}

	public static SystemInfo[] Systems(Document doc)
	{
		return (from MechanicalSystem s in new FilteredElementCollector(doc).OfClass(typeof(MechanicalSystem))
			select new
			{
				s = s,
				ducts = s.DuctNetwork.Cast<Element>().Where(IsDuct).ToList()
			} into x
			where x.ducts.Count > 0
			select new SystemInfo
			{
				id = x.s.UniqueId,
				name = x.s.Name,
				kind = Kind(x.s),
				q = Math.Round(((IEnumerable<Element>)x.ducts).Max((Func<Element, double>)Flow) * 101.94064773120002),
				l = Math.Round(((IEnumerable<Element>)x.ducts).Sum((Func<Element, double>)Length) * 0.3048, 1)
			} into x
			orderby x.q descending, x.name
			select x).ToArray();
	}

	private static double Flow(Element e)
	{
		return e.get_Parameter(BuiltInParameter.RBS_DUCT_FLOW_PARAM)?.AsDouble() ?? 0.0;
	}

	private static double Length(Element e)
	{
		return e.get_Parameter(BuiltInParameter.CURVE_ELEM_LENGTH)?.AsDouble() ?? 0.0;
	}

	internal static IEnumerable<Connector> Connectors(Element e)
	{
		ConnectorManager connectorManager = ((e is MEPCurve mEPCurve) ? mEPCurve.ConnectorManager : (e as FamilyInstance)?.MEPModel?.ConnectorManager);
		if (connectorManager != null)
		{
			return from Connector x in connectorManager.Connectors
				where x.Domain == Domain.DomainHvac && (x.ConnectorType & ConnectorType.Physical) != 0
				select x;
		}
		return Enumerable.Empty<Connector>();
	}

	internal static IEnumerable<Connector> Linked(Connector c)
	{
		if (c.IsConnected)
		{
			return from Connector r in c.AllRefs
				where r.Owner != null && r.Owner.Id != c.Owner.Id && r.Domain == Domain.DomainHvac && (r.ConnectorType & ConnectorType.Physical) != 0
				select r;
		}
		return Enumerable.Empty<Connector>();
	}

	private static bool InSystem(Connector c, ElementId sys)
	{
		if (c.MEPSystem != null)
		{
			return c.MEPSystem.Id == sys;
		}
		return true;
	}

	private static bool Is(Element e, BuiltInCategory cat)
	{
		if (e.Category != null)
		{
			return e.Category.Id == new ElementId(cat);
		}
		return false;
	}

	private static Dictionary<ElementId, Node> Tree(MechanicalSystem sys, List<string> notes)
	{
		Element element = sys.BaseEquipment;
		if (element == null || !Connectors(element).Any((Connector c) => InSystem(c, sys.Id) && Linked(c).Any()))
		{
			double top = sys.DuctNetwork.Cast<Element>().Where(IsDuct).Max((Func<Element, double>)Flow);
			element = (from c in sys.DuctNetwork.Cast<Element>().SelectMany(Connectors).SelectMany(Linked)
				where Is(c.Owner, BuiltInCategory.OST_MechanicalEquipment) && InSystem(c, sys.Id) && NetFlow(c) >= 0.9 * top
				select c).OrderByDescending(NetFlow).FirstOrDefault()?.Owner;
		}
		if (element == null)
		{
			element = (from d in sys.DuctNetwork.Cast<Element>().Where(IsDuct).ToList()
				orderby Math.Round(Flow(d), 3) descending, Connectors(d).Count((Connector c) => Linked(c).Any())
				select d).First();
			notes.Add("Aucun équipement raccordé (CTA, ventilateur) ne porte le débit total. Le départ est la gaine qui a le plus grand débit.");
		}
		Dictionary<ElementId, Node> seen = new Dictionary<ElementId, Node> { [element.Id] = new Node
		{
			El = element
		} };
		Queue<Node> queue = new Queue<Node>(seen.Values);
		while (queue.Count > 0)
		{
			Node node = queue.Dequeue();
			foreach (Connector item in from c in Connectors(node.El)
				where InSystem(c, sys.Id)
				select c)
			{
				foreach (Connector item2 in from r in Linked(item)
					where InSystem(r, sys.Id) && !seen.ContainsKey(r.Owner.Id)
					select r)
				{
					Node node2 = new Node
					{
						El = item2.Owner,
						Parent = node,
						In = item2,
						ParentOut = item,
						Depth = node.Depth + 1
					};
					node.Leaf = false;
					seen[item2.Owner.Id] = node2;
					queue.Enqueue(node2);
				}
			}
		}
		return seen;
	}

	private static MechanicalSystem SystemOf(Element e)
	{
		return ((e as MEPCurve)?.MEPSystem as MechanicalSystem) ?? (from c in Connectors(e)
			select c.MEPSystem).OfType<MechanicalSystem>().FirstOrDefault();
	}

	private static string Kind(MechanicalSystem s)
	{
		if (s.SystemType != DuctSystemType.SupplyAir)
		{
			if (s.SystemType != DuctSystemType.ReturnAir)
			{
				if (s.SystemType != DuctSystemType.ExhaustAir)
				{
					return "AIR";
				}
				return "EXT";
			}
			return "REP";
		}
		return "SOUF";
	}

	public static LoadResult Load(Document doc, string sysId, ElementId terminal)
	{
		MechanicalSystem sys = (doc.GetElement(sysId) as MechanicalSystem) ?? throw new System.InvalidOperationException("Ce réseau n'existe plus dans la maquette. Actualise la liste.");
		List<string> list = new List<string>();
		Dictionary<ElementId, Node> dictionary = Tree(sys, list);
		List<Node> list2 = ((terminal != null) ? dictionary.Values.Where((Node n) => n.El.Id == terminal).ToList() : dictionary.Values.Where((Node n) => n.Parent != null && (Is(n.El, BuiltInCategory.OST_DuctTerminal) || (n.Leaf && Is(n.El, BuiltInCategory.OST_MechanicalEquipment)))).ToList());
		if (terminal != null && list2.Count == 0)
		{
			throw new System.InvalidOperationException("Cette bouche n'est pas raccordée au départ du réseau.");
		}
		if (list2.Count == 0)
		{
			list2 = dictionary.Values.Where((Node n) => n.Leaf).ToList();
			list.Add("Aucune bouche trouvée : le calcul va jusqu'au bout des gaines.");
		}
		return Result(sys, from n in list2
			select Build(n, sys, null) into p
			where p.rows.Length != 0
			select p, list);
	}

	public static LoadResult LoadTerminal(UIDocument uidoc)
	{
		Reference reference = uidoc.Selection.PickObject(ObjectType.Element, new TerminalFilter(), "Clique sur une bouche ou un diffuseur");
		Element element = uidoc.Document.GetElement(reference);
		MechanicalSystem mechanicalSystem = SystemOf(element) ?? throw new System.InvalidOperationException("Cette bouche n'appartient à aucun réseau.");
		return Load(uidoc.Document, mechanicalSystem.UniqueId, element.Id);
	}

	public static LoadResult LoadSelection(Document doc, ICollection<ElementId> ids)
	{
		List<Element> list = ids.Select(doc.GetElement).Where(IsDuct).ToList();
		if (list.Count == 0)
		{
			throw new System.InvalidOperationException("Sélectionne d'abord des gaines dans Revit.");
		}
		MechanicalSystem sys = SystemOf(list[0]) ?? throw new System.InvalidOperationException("Ces gaines n'appartiennent à aucun réseau.");
		List<string> list2 = new List<string>();
		Dictionary<ElementId, Node> dictionary = Tree(sys, list2);
		HashSet<ElementId> picked = new HashSet<ElementId>(list.Select((Element d) => d.Id));
		PathInfo pathInfo = Build((from n in dictionary.Values
			where picked.Contains(n.El.Id)
			orderby n.Depth descending
			select n).FirstOrDefault() ?? throw new System.InvalidOperationException("Ces gaines ne sont pas raccordées au départ du réseau."), sys, picked);
		int num = pathInfo.rows.SelectMany((Row r) => r.ids).Distinct().Count();
		if (num < picked.Count)
		{
			list2.Add(picked.Count - num + " gaine(s) ignorée(s) : elles ne sont pas sur le même chemin.");
		}
		return Result(sys, new PathInfo[1] { pathInfo }, list2);
	}

	private static LoadResult Result(MechanicalSystem sys, IEnumerable<PathInfo> paths, List<string> notes)
	{
		PathInfo[] array = paths.ToArray();
		if (array.Length == 0)
		{
			throw new System.InvalidOperationException("Aucune gaine trouvée sur ce chemin.");
		}
		if (array.Any((PathInfo p) => p.rows.Any((Row r) => r.q <= 0.0)))
		{
			notes.Add("Débit absent sur certaines gaines. Saisis-le dans le tableau, ou complète les bouches dans Revit.");
		}
		if (array.Any((PathInfo p) => p.rows.Zip(p.rows.Skip(1), (Row x, Row y) => y.q > x.q + 2.0).Any((bool up) => up)))
		{
			notes.Add("Le débit augmente le long d'un chemin : l'air a plusieurs entrées ou sorties. Contrôle le chemin et les débits.");
		}
		if (array.Any((PathInfo p) => p.rows.Any((Row r) => r.oval)))
		{
			notes.Add("Ce réseau contient des gaines ovales. Le calcul les traite comme des gaines rectangulaires.");
		}
		return new LoadResult
		{
			name = sys.Name,
			paths = array,
			notes = notes.ToArray()
		};
	}

	private static PathInfo Build(Node end, MechanicalSystem sys, HashSet<ElementId> only)
	{
		List<Node> list = new List<Node>();
		for (Node node = end; node != null; node = node.Parent)
		{
			list.Insert(0, node);
		}
		List<Part> list2 = new List<Part>();
		Part part = new Part();
		for (int i = 0; i < list.Count; i++)
		{
			Node node2 = list[i];
			Connector exit = ((i + 1 < list.Count) ? list[i + 1].ParentOut : null);
			if (!IsDuct(node2.El))
			{
				if (node2.Parent != null)
				{
					Fitting(node2, exit, part);
				}
				continue;
			}
			if (only != null && !only.Contains(node2.El.Id))
			{
				part = new Part();
				continue;
			}
			List<Row> list3 = Cut(node2, exit).ToList();
			if (list3.Count > 1)
			{
				for (int j = 0; j < list3.Count; j++)
				{
					list3[j].cut = j;
				}
			}
			foreach (Row item in list3)
			{
				Part part2 = list2.LastOrDefault();
				if (part2 == null || part2.Cut || list3.Count > 1 || Math.Abs(part2.Row.q - item.q) > 1.0 || part2.Row.a != item.a || part2.Row.b != item.b || part2.Row.tn != item.tn)
				{
					Part obj = new Part
					{
						Row = item,
						Cut = (list3.Count > 1)
					};
					part2 = obj;
					list2.Add(obj);
				}
				else
				{
					part2.Row.l += item.l;
				}
				if (!part2.Ids.Contains(node2.El.UniqueId))
				{
					part2.Ids.Add(node2.El.UniqueId);
				}
				Move(part, part2);
			}
		}
		if (list2.Count > 0)
		{
			Move(part, list2[list2.Count - 1]);
		}
		for (int k = 0; k < list2.Count; k++)
		{
			Part part3 = list2[k];
			Row row = part3.Row;
			row.rep = Kind(sys) + (k + 1);
			row.l = Math.Round(row.l, 2);
			row.ids = part3.Ids.ToArray();
			Slot(part3.Joints, out row.t1, out row.n1);
			Slot(part3.Gear, out row.t2, out row.n2);
			Slot(part3.Elbows, out row.t3, out row.n3);
		}
		return new PathInfo
		{
			terminal = end.El.UniqueId,
			rows = list2.Select((Part p) => p.Row).ToArray()
		};
	}

	private static void Move(Part from, Part to)
	{
		to.Joints.AddRange(from.Joints);
		to.Gear.AddRange(from.Gear);
		to.Elbows.AddRange(from.Elbows);
		from.Joints.Clear();
		from.Gear.Clear();
		from.Elbows.Clear();
	}

	private static void Slot(List<string> names, out string text, out int count)
	{
		List<string> list = names.Distinct().ToList();
		text = ((list.Count < 2) ? (list.FirstOrDefault() ?? "") : string.Join(" + ", list.Select(delegate(string k)
		{
			int num = names.Count((string x) => x == k);
			return (num <= 1) ? k : (num + " × " + k);
		})));
		count = ((list.Count == 1) ? names.Count : ((list.Count != 0) ? 1 : 0));
	}

	private static IEnumerable<Row> Cut(Node n, Connector exit)
	{
		Element el = n.El;
		double b = 0.0;
		bool oval = false;
		ConnectorProfileType connectorProfileType = ((el is FlexDuct flexDuct) ? flexDuct.FlexDuctType.Shape : ((Duct)el).DuctType.Shape);
		double a;
		if (connectorProfileType == ConnectorProfileType.Round)
		{
			a = P(BuiltInParameter.RBS_CURVE_DIAMETER_PARAM);
		}
		else
		{
			a = P(BuiltInParameter.RBS_CURVE_WIDTH_PARAM);
			b = P(BuiltInParameter.RBS_CURVE_HEIGHT_PARAM);
			oval = connectorProfileType == ConnectorProfileType.Oval;
		}
		Line line;
		if (el is Duct)
		{
			Curve curve = (el.Location as LocationCurve)?.Curve;
			line = curve as Line;
			if ((object)line != null)
			{
				double start = Pos((n.In ?? (from c in Connectors(el)
					where c.ConnectorType == ConnectorType.End && c.Id != exit?.Id
					select c).OrderByDescending(RawFlow).First()).Origin);
				double num = ((exit != null) ? Pos(exit.Origin) : ((start < line.Length / 2.0) ? line.Length : 0.0));
				double dir = Math.Sign(num - start);
				if (dir == 0.0)
				{
					dir = 1.0;
				}
				var ahead = (from c in Connectors(el)
					where n.In == null || c.Id != n.In.Id
					select new
					{
						t = (Pos(c.Origin) - start) * dir,
						q = ConnectorFlow(c),
						stub = ((c.ConnectorType == ConnectorType.Curve && exit != null && exit.ConnectorType == ConnectorType.End) ? Stub(c) : 0.0)
					} into x
					where x.t > 0.001
					orderby x.t
					select x).ToList();
				double total = Math.Abs(num - start);
				double from = 0.0;
				if (ahead.Sum(x => x.q) < 1E-06)
				{
					yield return New(Flow(el), total);
					yield break;
				}
				List<double> first = (from x in ahead
					where x.t < total - 0.001 && !(total - x.t < x.stub)
					select x.t).ToList();
				foreach (double cut in first.Concat(new double[1] { total }).ToList())
				{
					if (!(cut - from < 0.001))
					{
						yield return New(ahead.Where(x => x.t > from + 0.001).Sum(x => x.q), cut - from);
						from = cut;
					}
				}
				yield break;
			}
		}
		yield return New(Flow(el), Length(el));
		Row New(double q, double len)
		{
			return new Row
			{
				tn = el.Name,
				a = a,
				b = b,
				oval = oval,
				q = Math.Round(q * 101.94064773120002),
				l = len * 0.3048
			};
		}
		double P(BuiltInParameter p)
		{
			return Math.Round((el.get_Parameter(p)?.AsDouble() ?? 0.0) * 304.8, 1);
		}
		double Pos(XYZ p)
		{
			return (p - line.GetEndPoint(0)).DotProduct(line.Direction);
		}
		static double Stub(Connector c)
		{
			return (from r in Linked(c)
				select (r.Shape != ConnectorProfileType.Round) ? (Math.Max(r.Width, r.Height) / 2.0) : r.Radius).DefaultIfEmpty(0.0).Max() + 125.0 / 254.0;
		}
	}

	private static double ConnectorFlow(Connector c)
	{
		List<Connector> list = Linked(c).ToList();
		if (list.Count != 0)
		{
			if (c.ConnectorType != ConnectorType.Curve)
			{
				return RawFlow(c);
			}
			return ((IEnumerable<Connector>)list).Sum((Func<Connector, double>)RawFlow);
		}
		return 0.0;
	}

	private static double NetFlow(Connector c)
	{
		return Linked(c).Select(RawFlow).DefaultIfEmpty(0.0).Max();
	}

	internal static double RawFlow(Connector c)
	{
		try
		{
			return Math.Abs(c.Flow);
		}
		catch (Autodesk.Revit.Exceptions.ApplicationException)
		{
			return 0.0;
		}
	}

	private static double Area(Connector c)
	{
		if (c.Shape != ConnectorProfileType.Round)
		{
			return c.Width * c.Height;
		}
		return Math.PI * c.Radius * c.Radius;
	}

	private static void Fitting(Node n, Connector exit, Part to)
	{
		Element el = n.El;
		if (Is(el, BuiltInCategory.OST_DuctTerminal))
		{
			to.Gear.Add("Bouche");
			return;
		}
		if (!Is(el, BuiltInCategory.OST_DuctFitting))
		{
			to.Gear.Add((!Is(el, BuiltInCategory.OST_DuctAccessory)) ? "Équipement" : ((el as FamilyInstance)?.Symbol.FamilyName ?? "Accessoire"));
			return;
		}
		double num = ((exit == null || n.In == null) ? 0.0 : (n.In.CoordinateSystem.BasisZ.Negate().AngleTo(exit.CoordinateSystem.BasisZ) * 180.0 / Math.PI));
		switch (((el as FamilyInstance)?.MEPModel as MechanicalFitting)?.PartType)
		{
		case PartType.Elbow:
			to.Elbows.Add("Coude " + Math.Round(num) + "°");
			break;
		case PartType.Tee:
		case PartType.Wye:
		case PartType.LateralTee:
			to.Joints.Add((num < 10.0) ? "Té passage" : "Té dérivation");
			break;
		case PartType.Cross:
		case PartType.LateralCross:
			to.Joints.Add((num < 10.0) ? "Croix passage" : "Croix dérivation");
			break;
		case PartType.Transition:
		{
			bool flag = !((exit?.MEPSystem ?? n.In?.MEPSystem) is MechanicalSystem mechanicalSystem) || mechanicalSystem.SystemType == DuctSystemType.SupplyAir;
			bool flag2 = exit != null && n.In != null && Area(exit) > Area(n.In) * 1.01;
			bool flag3 = exit != null && n.In != null && Area(exit) < Area(n.In) * 0.99;
			to.Joints.Add((flag ? flag2 : flag3) ? "Élargissement" : "Réduction");
			break;
		}
		case PartType.TapPerpendicular:
		case PartType.TapAdjustable:
		case PartType.SpudPerpendicular:
		case PartType.SpudAdjustable:
			to.Joints.Add("Piquage");
			break;
		case PartType.Offset:
			to.Joints.Add("Dévoiement");
			break;
		default:
			to.Joints.Add("Raccord");
			break;
		case PartType.Cap:
		case PartType.Union:
			break;
		}
	}
}
