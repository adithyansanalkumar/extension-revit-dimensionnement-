using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using DimAerau.Adaptation;

namespace DimAerau;

internal class Raccords
{
	private class Impossible : Exception
	{
		public readonly string Key;

		public Impossible(string key)
		{
			Key = key;
		}
	}

	private class Cover
	{
		public bool Lining;

		public ElementId Type;

		public double Thickness;
	}

	private class End
	{
		public string Duct;

		public XYZ At;
	}

	private class Junction
	{
		public string Key;

		public PartType Part;

		public ElementId Type;

		public End[] Ends;

		public List<Cover> Covers;

		public List<ElementId> Old;
	}

	private class Tap
	{
		public string Key;

		public string Host;

		public XYZ On;

		public double Half;

		public ElementId Type;

		public End Branch;

		public List<Cover> Covers;

		public List<ElementId> Old;
	}

	private class Piece
	{
		public Element Duct;

		public XYZ Start;

		public Size Want;

		public List<int> Parts = new List<int>();
	}

	private const double M = 0.3048;

	private const double Mm = 304.8;

	private readonly Document _doc;

	private readonly Size[] _items;

	private readonly bool _cut;

	private readonly bool _rebuild;

	private readonly HashSet<string> _skip = new HashSet<string>();

	public readonly List<Problem> Problems = new List<Problem>();

	public readonly List<Part> Parts = new List<Part>();

	public int Cuts;

	public int Kept;

	public int NoRoom;

	public Raccords(Document doc, Size[] items, bool cut, bool rebuild)
	{
		_doc = doc;
		_items = items;
		_cut = cut;
		_rebuild = rebuild;
	}

	public void Run()
	{
		while (true)
		{
			using SubTransaction subTransaction = new SubTransaction(_doc);
			subTransaction.Start();
			Problems.Clear();
			Parts.Clear();
			Cuts = 0;
			Kept = 0;
			NoRoom = 0;
			try
			{
				Work();
				subTransaction.Commit();
				Kept += _skip.Count((string k) => k[0] == 'J');
				NoRoom += _skip.Count((string k) => k[0] == 'C');
				break;
			}
			catch (Impossible impossible)
			{
				subTransaction.RollBack();
				if (!_skip.Add(impossible.Key))
				{
					throw;
				}
			}
		}
	}

	private void Work()
	{
		Dictionary<string, Element> ducts = new Dictionary<string, Element>();
		Dictionary<string, List<Piece>> dictionary = new Dictionary<string, List<Piece>>();
		Dictionary<string, List<XYZ>> points = new Dictionary<string, List<XYZ>>();
		foreach (IGrouping<string, Size> item in from x in _items
			group x by x.id)
		{
			Element element = _doc.GetElement(item.Key);
			if (element == null || !Reseau.IsDuct(element))
			{
				Problems.Add(new Problem
				{
					id = item.Key,
					text = "Gaine absente de la maquette active."
				});
				continue;
			}
			ducts[item.Key] = element;
			dictionary[item.Key] = Plan(element, item.OrderBy((Size x) => x.cut).ToList(), out var points2);
			points[item.Key] = points2;
		}
		List<Tap> list = ducts.Keys.Where((string key) => points[key].Count > 0).SelectMany((string key) => Taps(ducts[key])).ToList();
		List<Junction> list2 = (_rebuild ? Junctions(ducts.Values) : new List<Junction>());
		foreach (Junction item2 in list2)
		{
			_doc.Delete(item2.Old.Where((ElementId id2) => _doc.GetElement(id2) != null).ToList());
		}
		if (list2.Count > 0)
		{
			_doc.Regenerate();
		}
		foreach (string key in ducts.Keys)
		{
			Split(ducts[key], dictionary[key], points[key]);
			foreach (Piece item3 in dictionary[key])
			{
				using (SubTransaction subTransaction = new SubTransaction(_doc))
				{
					subTransaction.Start();
					try
					{
						Sections.Resize(_doc, item3.Duct, item3.Want);
						_doc.Regenerate();
						subTransaction.Commit();
					}
					catch (Exception ex)
					{
						subTransaction.RollBack();
						Problems.Add(new Problem
						{
							id = item3.Duct.UniqueId,
							text = ex.Message
						});
					}
				}
				for (int num = 0; num < item3.Parts.Count; num++)
				{
					Parts.Add(new Part
					{
						id = key,
						cut = item3.Parts[num],
						now = item3.Duct.UniqueId,
						nowCut = item3.Parts[num] - item3.Parts[0]
					});
				}
			}
		}
		foreach (Tap item4 in list)
		{
			Replace(item4, dictionary);
		}
		foreach (string id in ducts.Keys)
		{
			Reduce(id, dictionary[id], points[id], list.Where((Tap t) => t.Host == id).ToList());
		}
		foreach (Junction item5 in list2)
		{
			Rebuild(item5, dictionary);
		}
		Kept += Ajuste.Run(_doc, Parts, _skip);
	}

	private List<Piece> Plan(Element e, List<Size> want, out List<XYZ> points)
	{
		points = new List<XYZ>();
		Piece piece = new Piece
		{
			Duct = e,
			Want = want[0]
		};
		List<Piece> list = new List<Piece> { piece };
		piece.Parts.AddRange(want.Select((Size w) => w.cut).Distinct());
		if (!_cut || want.Count < 2 || !(e is Duct) || !((e.Location as LocationCurve)?.Curve is Line))
		{
			if (want.Any((Size w) => !Same(w, want[0])))
			{
				NoRoom++;
			}
			return list;
		}
		List<Connector> list2 = (from c in Reseau.Connectors(e)
			where c.ConnectorType == ConnectorType.End
			select c).OrderByDescending(Reseau.RawFlow).ToList();
		if (list2.Count != 2 || _skip.Contains("C" + e.UniqueId) || !(from c in Reseau.Connectors(e)
			where c.ConnectorType == ConnectorType.Curve && c.IsConnected
			select c).All(CanReplace))
		{
			NoRoom++;
			return list;
		}
		XYZ start = list2[0].Origin;
		XYZ axis = (list2[1].Origin - start).Normalize();
		double total = start.DistanceTo(list2[1].Origin);
		List<Tuple<double, double>> list3 = new List<Tuple<double, double>>();
		foreach (Tuple<double, double> item2 in from c in Reseau.Connectors(e)
			where c.ConnectorType == ConnectorType.Curve && c.IsConnected
			select Tuple.Create((c.Origin - start).DotProduct(axis), Half(c)) into t
			where t.Item1 > 0.001 && t.Item1 < total - 0.001
			orderby t.Item1
			select t)
		{
			if (list3.Count == 0 || item2.Item1 - list3[list3.Count - 1].Item1 > 0.001)
			{
				list3.Add(item2);
			}
			else if (item2.Item2 > list3[list3.Count - 1].Item2)
			{
				list3[list3.Count - 1] = item2;
			}
		}
		piece.Start = start;
		piece.Parts.Clear();
		piece.Parts.Add(want[0].cut);
		Piece piece2 = piece;
		foreach (Size item3 in want.Skip(1))
		{
			if (Same(item3, piece2.Want))
			{
				piece2.Parts.Add(item3.cut);
				continue;
			}
			int num = item3.cut - 1;
			string item = "C" + e.UniqueId + item3.cut;
			if (num < 0 || num >= list3.Count)
			{
				piece2.Parts.Add(item3.cut);
				NoRoom++;
				continue;
			}
			double num2 = list3[num].Item1 + list3[num].Item2 + 125.0 / 381.0;
			double num3 = ((num + 1 < list3.Count) ? (list3[num + 1].Item1 - list3[num + 1].Item2) : total);
			double num4 = Math.Max(0.8202099737532808, 1.5 * Math.Max(Math.Abs(item3.a - piece2.Want.a), Math.Abs(item3.b - piece2.Want.b)) / 304.8);
			if (_skip.Contains(item))
			{
				piece2.Parts.Add(item3.cut);
				continue;
			}
			if (num3 - num2 < num4)
			{
				piece2.Parts.Add(item3.cut);
				NoRoom++;
				continue;
			}
			points.Add(start + axis * num2);
			Piece obj = new Piece
			{
				Want = item3
			};
			piece2 = obj;
			list.Add(obj);
			piece2.Parts.Add(item3.cut);
		}
		return list;
	}

	private static bool CanReplace(Connector c)
	{
		return Reseau.Linked(c).All((Connector r) => Branch(r.Owner, r.Id, new List<ElementId>()) != null);
	}

	private static Connector Branch(Element tap, int at, List<ElementId> passed)
	{
		if (!(tap is FamilyInstance familyInstance) || !(familyInstance.MEPModel is MechanicalFitting))
		{
			return null;
		}
		List<Connector> list = (from x in Reseau.Connectors(tap)
			where x.Id != at
			select x).ToList();
		Connector connector = ((list.Count == 1) ? Walk(list[0], passed) : null);
		if (connector == null || !Reseau.IsDuct(connector.Owner) || connector.ConnectorType != ConnectorType.End)
		{
			return null;
		}
		return connector;
	}

	private IEnumerable<Tap> Taps(Element duct)
	{
		foreach (Connector c in from x in Reseau.Connectors(duct)
			where x.ConnectorType == ConnectorType.Curve && x.IsConnected
			select x)
		{
			foreach (Connector item in Reseau.Linked(c))
			{
				List<ElementId> list = new List<ElementId> { item.Owner.Id };
				Connector connector = Branch(item.Owner, item.Id, list);
				yield return new Tap
				{
					Key = "C" + duct.UniqueId,
					Host = duct.UniqueId,
					On = c.Origin,
					Half = Half(c),
					Type = item.Owner.GetTypeId(),
					Branch = new End
					{
						Duct = connector.Owner.UniqueId,
						At = connector.Origin
					},
					Covers = Covers(item.Owner.Id),
					Old = list
				};
			}
		}
	}

	private void Replace(Tap t, Dictionary<string, List<Piece>> plan)
	{
		FamilyInstance familyInstance;
		try
		{
			List<ElementId> list = t.Old.Where((ElementId id) => _doc.GetElement(id) != null).ToList();
			if (list.Count > 0)
			{
				_doc.Delete(list);
				_doc.Regenerate();
			}
			Element element = (from p in plan[t.Host]
				select p.Duct into d
				orderby ((LocationCurve)d.Location).Curve.Distance(t.On)
				select d).First();
			familyInstance = _doc.Create.NewTakeoffFitting(Find(t.Branch, plan), (MEPCurve)element);
			_doc.Regenerate();
		}
		catch (Exception)
		{
			throw new Impossible(t.Key);
		}
		KeepType(familyInstance, t.Type);
		Put(familyInstance, t.Covers);
	}

	private static bool Same(Size x, Size y)
	{
		if (Math.Abs(x.a - y.a) < 0.5)
		{
			return Math.Abs(x.b - y.b) < 0.5;
		}
		return false;
	}

	private static double Half(Connector c)
	{
		return (from r in Reseau.Linked(c)
			select (r.Shape != ConnectorProfileType.Round) ? (Math.Max(r.Width, r.Height) / 2.0) : r.Radius).DefaultIfEmpty(0.0).Max();
	}

	private void Split(Element duct, List<Piece> pieces, List<XYZ> points)
	{
		if (points.Count == 0)
		{
			return;
		}
		List<Element> parts = new List<Element> { duct };
		foreach (XYZ p in points)
		{
			Element element = parts.OrderBy((Element d) => ((LocationCurve)d.Location).Curve.Distance(p)).First();
			parts.Add(_doc.GetElement(MechanicalUtils.BreakCurve(_doc, element.Id, p)));
			_doc.Regenerate();
		}
		pieces[0].Duct = At(pieces[0].Start, null);
		for (int num = 1; num < pieces.Count; num++)
		{
			pieces[num].Duct = At(points[num - 1], pieces[num - 1].Duct);
		}
		Element At(XYZ point, Element but)
		{
			return (from d in parts
				where d.Id != but?.Id
				orderby ((LocationCurve)d.Location).Curve.Distance(point)
				select d).First();
		}
	}

	private void Reduce(string id, List<Piece> pieces, List<XYZ> points, List<Tap> taps)
	{
		for (int i = 0; i < points.Count; i++)
		{
			try
			{
				FamilyInstance e = _doc.Create.NewTransitionFitting(Nearest(pieces[i + 1].Duct, points[i]), Nearest(pieces[i].Duct, points[i]));
				_doc.Regenerate();
				if (!taps.All((Tap t) => pieces.Any((Piece p) => Holds(p.Duct, t))))
				{
					throw new InvalidOperationException();
				}
				Put(e, Covers(pieces[i].Duct.Id));
				Cuts++;
			}
			catch (Exception)
			{
				throw new Impossible("C" + id + pieces[i + 1].Parts[0]);
			}
		}
	}

	private static bool Holds(Element duct, Tap t)
	{
		Curve curve = ((LocationCurve)duct.Location).Curve;
		XYZ endPoint = curve.GetEndPoint(0);
		XYZ endPoint2 = curve.GetEndPoint(1);
		XYZ xYZ = (endPoint2 - endPoint).Normalize();
		XYZ xYZ2 = endPoint + xYZ * (t.On - endPoint).DotProduct(xYZ);
		if (curve.Distance(xYZ2) < 0.001 && xYZ2.DistanceTo(endPoint) > t.Half - 0.001)
		{
			return xYZ2.DistanceTo(endPoint2) > t.Half - 0.001;
		}
		return false;
	}

	private static Connector Nearest(Element duct, XYZ p)
	{
		return (from c in Reseau.Connectors(duct)
			where c.ConnectorType == ConnectorType.End
			orderby c.Origin.DistanceTo(p)
			select c).First();
	}

	private static PartType? PartOf(Element e)
	{
		return ((e as FamilyInstance)?.MEPModel as MechanicalFitting)?.PartType;
	}

	private static Connector Walk(Connector from, List<ElementId> passed)
	{
		Connector c = Reseau.Linked(from).FirstOrDefault();
		while (c != null && PartOf(c.Owner) == PartType.Transition && !passed.Contains(c.Owner.Id))
		{
			passed.Add(c.Owner.Id);
			Connector connector = Reseau.Connectors(c.Owner).FirstOrDefault((Connector x) => x.Id != c.Id);
			c = ((connector == null) ? null : Reseau.Linked(connector).FirstOrDefault());
		}
		return c;
	}

	private List<Junction> Junctions(IEnumerable<Element> ducts)
	{
		Dictionary<string, Junction> dictionary = new Dictionary<string, Junction>();
		HashSet<string> hashSet = new HashSet<string>();
		foreach (Element duct in ducts)
		{
			foreach (Connector item in from x in Reseau.Connectors(duct)
				where x.ConnectorType == ConnectorType.End
				select x)
			{
				Element element = Walk(item, new List<ElementId>())?.Owner;
				PartType? partType = ((element == null) ? ((PartType?)null) : PartOf(element));
				if (partType != PartType.Elbow && partType != PartType.Tee && partType != PartType.Cross)
				{
					continue;
				}
				string text = "J" + element.UniqueId;
				if (!hashSet.Add(text) || _skip.Contains(text))
				{
					continue;
				}
				List<ElementId> list = new List<ElementId>();
				List<End> list2 = new List<End>();
				List<XYZ> list3 = new List<XYZ>();
				foreach (Connector item2 in Reseau.Connectors(element))
				{
					Connector connector = Walk(item2, list);
					if (connector == null || !Reseau.IsDuct(connector.Owner) || connector.ConnectorType != ConnectorType.End)
					{
						list2.Clear();
						break;
					}
					list2.Add(new End
					{
						Duct = connector.Owner.UniqueId,
						At = connector.Origin
					});
					list3.Add(item2.CoordinateSystem.BasisZ);
				}
				if (list2.Count != ((partType == PartType.Elbow) ? 2 : ((partType == PartType.Tee) ? 3 : 4)))
				{
					Kept++;
					continue;
				}
				list.Insert(0, element.Id);
				dictionary[text] = new Junction
				{
					Key = text,
					Part = partType.Value,
					Type = element.GetTypeId(),
					Ends = Order(list2, list3),
					Covers = Covers(element.Id),
					Old = list
				};
			}
		}
		HashSet<ElementId> hashSet2 = new HashSet<ElementId>(dictionary.Values.SelectMany((Junction j) => j.Old));
		foreach (Element item3 in (from c in ducts.SelectMany(Reseau.Connectors).SelectMany(Reseau.Linked)
			select c.Owner into o
			where PartOf(o) == PartType.Transition
			select o).ToList())
		{
			string text2 = "J" + item3.UniqueId;
			if (hashSet2.Contains(item3.Id) || !hashSet.Add(text2) || _skip.Contains(text2))
			{
				continue;
			}
			List<Connector> list4 = (from c in Reseau.Connectors(item3)
				select Reseau.Linked(c).FirstOrDefault()).ToList();
			if (list4.Count == 2 && !list4.Any((Connector c) => c == null || !(c.Owner is Duct) || c.ConnectorType != ConnectorType.End) && Coaxial(list4[0], list4[1]))
			{
				dictionary[text2] = new Junction
				{
					Key = text2,
					Part = PartType.Transition,
					Type = item3.GetTypeId(),
					Ends = (from c in list4.OrderBy(Room)
						select new End
						{
							Duct = c.Owner.UniqueId,
							At = c.Origin
						}).ToArray(),
					Covers = Covers(item3.Id),
					Old = new List<ElementId> { item3.Id }
				};
			}
		}
		return dictionary.Values.OrderBy((Junction j) => (j.Part != PartType.Transition) ? 1 : 0).ToList();
	}

	private static bool Coaxial(Connector a, Connector b)
	{
		XYZ basisZ = a.CoordinateSystem.BasisZ;
		XYZ xYZ = b.Origin - a.Origin;
		if (basisZ.DotProduct(b.CoordinateSystem.BasisZ) < -0.999)
		{
			return (xYZ - basisZ * xYZ.DotProduct(basisZ)).GetLength() < 0.001;
		}
		return false;
	}

	private static double Room(Connector end)
	{
		return (from c in Reseau.Connectors(end.Owner)
			where c.ConnectorType == ConnectorType.Curve && c.IsConnected
			select c.Origin.DistanceTo(end.Origin)).DefaultIfEmpty(double.MaxValue).Min();
	}

	private FamilyInstance Join(Connector keep, Connector move)
	{
		Element owner = move.Owner;
		Curve curve = ((LocationCurve)owner.Location).Curve;
		XYZ origin = move.Origin;
		XYZ origin2 = keep.Origin;
		((LocationCurve)owner.Location).Curve = ((curve.GetEndPoint(0).DistanceTo(origin) < curve.GetEndPoint(1).DistanceTo(origin)) ? Line.CreateBound(origin2, curve.GetEndPoint(1)) : Line.CreateBound(curve.GetEndPoint(0), origin2));
		_doc.Regenerate();
		move = Nearest(owner, origin2);
		bool same = keep.Shape == move.Shape && (keep.Shape == ConnectorProfileType.Round
			? Math.Abs(keep.Radius - move.Radius) < 0.0001
			: Math.Abs(keep.Width - move.Width) < 0.0001 && Math.Abs(keep.Height - move.Height) < 0.0001);
		if (same)
		{
			keep.ConnectTo(move);
			return null;
		}
		return _doc.Create.NewTransitionFitting(move, keep);
	}

	private static End[] Order(List<End> ends, List<XYZ> dirs)
	{
		if (ends.Count < 3)
		{
			return ends.ToArray();
		}
		var best = (from i in Enumerable.Range(0, ends.Count)
			from j in Enumerable.Range(0, i)
			orderby dirs[i].DotProduct(dirs[j])
			select new { i, j }).First();
		return new End[2]
		{
			ends[best.j],
			ends[best.i]
		}.Concat(ends.Where((End e, int n) => n != best.i && n != best.j)).ToArray();
	}

	private void Rebuild(Junction j, Dictionary<string, List<Piece>> plan)
	{
		FamilyInstance familyInstance;
		try
		{
			Connector[] array = j.Ends.Select((End e) => Find(e, plan)).ToArray();
			familyInstance = ((j.Part == PartType.Transition) ? Join(array[0], array[1]) : ((j.Part == PartType.Elbow) ? _doc.Create.NewElbowFitting(array[0], array[1]) : ((j.Part == PartType.Tee) ? Ajuste.Tee(_doc.Create, array[0], array[1], array[2]) : _doc.Create.NewCrossFitting(array[0], array[1], array[2], array[3]))));
			_doc.Regenerate();
		}
		catch (Exception)
		{
			throw new Impossible(j.Key);
		}
		if (familyInstance == null)
		{
			return;
		}
		KeepType(familyInstance, j.Type);
		Put(familyInstance, j.Covers);
		foreach (Element item in (from r in Reseau.Connectors(familyInstance).SelectMany(Reseau.Linked)
			select r.Owner into o
			where PartOf(o) == PartType.Transition
			select o).ToList())
		{
			Put(item, j.Covers);
		}
	}

	private Connector Find(End e, Dictionary<string, List<Piece>> plan)
	{
		IEnumerable<Element> source;
		if (!plan.TryGetValue(e.Duct, out var value))
		{
			IEnumerable<Element> enumerable = new Element[1] { _doc.GetElement(e.Duct) };
			source = enumerable;
		}
		else
		{
			source = value.Select((Piece x) => x.Duct);
		}
		return (from d in source
			select Nearest(d, e.At) into x
			orderby x.Origin.DistanceTo(e.At)
			select x).First();
	}

	private void KeepType(FamilyInstance f, ElementId type)
	{
		if (f.GetTypeId() == type)
		{
			return;
		}
		using SubTransaction subTransaction = new SubTransaction(_doc);
		subTransaction.Start();
		try
		{
			int num = Open(f);
			f.ChangeTypeId(type);
			_doc.Regenerate();
			if (Open(f) > num)
			{
				subTransaction.RollBack();
			}
			else
			{
				subTransaction.Commit();
			}
		}
		catch (Exception)
		{
			if (subTransaction.HasStarted() && !subTransaction.HasEnded())
			{
				subTransaction.RollBack();
			}
		}
	}

	private static int Open(Element e)
	{
		return Reseau.Connectors(e).Count((Connector c) => !c.IsConnected);
	}

	private List<Cover> Covers(ElementId id)
	{
		return (from x in InsulationLiningBase.GetInsulationIds(_doc, id).Concat(InsulationLiningBase.GetLiningIds(_doc, id)).Select(_doc.GetElement)
				.OfType<InsulationLiningBase>()
			select new Cover
			{
				Lining = (x is DuctLining),
				Type = x.GetTypeId(),
				Thickness = x.Thickness
			}).ToList();
	}

	private void Put(Element e, List<Cover> covers)
	{
		foreach (Cover item in covers.Where((Cover c) => (c.Lining ? InsulationLiningBase.GetLiningIds(_doc, e.Id) : InsulationLiningBase.GetInsulationIds(_doc, e.Id)).Count == 0))
		{
			if (item.Lining)
			{
				DuctLining.Create(_doc, e.Id, item.Type, item.Thickness);
			}
			else
			{
				DuctInsulation.Create(_doc, e.Id, item.Type, item.Thickness);
			}
		}
	}
}
