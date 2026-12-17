using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.Creation;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.Exceptions;

namespace DimAerau.Adaptation;

public static class Ajuste
{
	private class Dim
	{
		public bool Round;

		public double A;

		public double B;

		public double Area
		{
			get
			{
				if (!Round)
				{
					return A * B;
				}
				return Math.PI * A * A;
			}
		}
	}

	private class Arm
	{
		public Duct Duct;

		public int Near;

		public int Far;

		public XYZ Out;
	}

	private const double Tol = 0.0005;

	private const double MinDuct = 0.09842519685039369;

	private const double Sleeve = 0.49212598425196846;

	public static int Run(Autodesk.Revit.DB.Document doc, IEnumerable parts, HashSet<string> skip)
	{
		List<string> list = new List<string>();
		foreach (object part in parts)
		{
			if (part.GetType().GetField("now").GetValue(part) is string item && !list.Contains(item))
			{
				list.Add(item);
			}
		}
		return Run(doc, list, skip);
	}

	public static int Run(Autodesk.Revit.DB.Document doc, IList<string> ducts, HashSet<string> skip)
	{
		doc.Regenerate();
		Queue<ElementId> queue = new Queue<ElementId>();
		HashSet<ElementId> hashSet = new HashSet<ElementId>();
		foreach (string duct in ducts)
		{
			Element element = doc.GetElement(duct);
			if (element == null)
			{
				continue;
			}
			foreach (Connector item in Ends(element))
			{
				Enqueue(Other(item), queue, hashSet);
			}
		}
		List<ElementId> list = new List<ElementId>();
		while (queue.Count > 0)
		{
			ElementId elementId = queue.Dequeue();
			if (!(doc.GetElement(elementId) is FamilyInstance f) || !hashSet.Add(elementId))
			{
				continue;
			}
			list.Add(elementId);
			Fit(doc, f, hashSet);
			if (!(doc.GetElement(elementId) is FamilyInstance e))
			{
				continue;
			}
			foreach (Connector item2 in Ends(e))
			{
				Enqueue(Other(item2), queue, hashSet);
			}
		}
		int num = 0;
		foreach (ElementId item3 in list)
		{
			Element element2 = doc.GetElement(item3);
			if (element2 != null && !Matches(element2) && (skip == null || !skip.Contains("J" + element2.UniqueId)))
			{
				num++;
			}
		}
		return num;
	}

	private static void Enqueue(Connector far, Queue<ElementId> queue, HashSet<ElementId> done)
	{
		if (far != null && !done.Contains(far.Owner.Id) && Part(far.Owner) != PartType.Transition && (Is(far.Owner, BuiltInCategory.OST_DuctFitting) || Is(far.Owner, BuiltInCategory.OST_DuctAccessory)))
		{
			queue.Enqueue(far.Owner.Id);
		}
	}

	private static void Fit(Autodesk.Revit.DB.Document doc, FamilyInstance f, HashSet<ElementId> done)
	{
		bool flag = Is(f, BuiltInCategory.OST_DuctAccessory);
		Dictionary<int, Dim> want = new Dictionary<int, Dim>();
		List<int> list = new List<int>();
		foreach (Connector item in Ends(f))
		{
			Connector connector = Other(item);
			if (connector == null)
			{
				continue;
			}
			if (flag && Part(connector.Owner) == PartType.Transition)
			{
				Connector connector2 = Through(connector);
				if (connector2 != null && connector2.Owner is Duct && connector2.Shape == item.Shape)
				{
					want[item.Id] = Facing(item, connector2);
					list.Add(item.Id);
					continue;
				}
			}
			if (connector.Owner is MEPCurve || done.Contains(connector.Owner.Id) || Is(connector.Owner, BuiltInCategory.OST_DuctTerminal) || Is(connector.Owner, BuiltInCategory.OST_MechanicalEquipment))
			{
				want[item.Id] = Facing(item, connector);
			}
		}
		List<Connector> list2 = Ends(f).ToList();
		if (want.Count == 1 && list2.Count == 2)
		{
			Connector connector3 = list2.First((Connector c) => !want.ContainsKey(c.Id));
			Dim dim = want.Values.First();
			if (Other(connector3) != null && dim.Round == (connector3.Shape == ConnectorProfileType.Round))
			{
				want[connector3.Id] = dim;
			}
		}
		List<int> list3 = want.Keys.OrderByDescending((int key) => want[key].Area).ToList();
		for (int num = 0; num < 2; num++)
		{
			foreach (int k in list3)
			{
				if (!Same(Read(End(f, k)), want[k]))
				{
					Adapt(doc, f, k, want[k], (from x in list3.TakeWhile((int x) => x != k)
						where Same(Read(End(f, x)), want[x])
						select x).ToDictionary((int x) => x, (int x) => want[x]));
				}
			}
		}
		foreach (int item2 in list)
		{
			if (Same(Read(End(f, item2)), want[item2]))
			{
				DropReducer(doc, f, item2);
			}
		}
	}

	private static bool Adapt(Autodesk.Revit.DB.Document doc, FamilyInstance f, int k, Dim want, Dictionary<int, Dim> keep)
	{
		Connector connector = End(f, k);
		Dim dim = Read(connector);
		if (dim == null || dim.Round != want.Round)
		{
			return false;
		}
		MEPFamilyConnectorInfo mEPFamilyConnectorInfo = connector.GetMEPConnectorInfo() as MEPFamilyConnectorInfo;
		List<Tuple<Definition, double>> direct = new List<Tuple<Definition, double>>();
		if (mEPFamilyConnectorInfo != null)
		{
			if (want.Round)
			{
				Link(doc, mEPFamilyConnectorInfo, BuiltInParameter.CONNECTOR_RADIUS, want.A, direct);
				if (direct.Count == 0)
				{
					Link(doc, mEPFamilyConnectorInfo, BuiltInParameter.CONNECTOR_DIAMETER, want.A * 2.0, direct);
				}
			}
			else
			{
				Link(doc, mEPFamilyConnectorInfo, BuiltInParameter.CONNECTOR_WIDTH, want.A, direct);
				Link(doc, mEPFamilyConnectorInfo, BuiltInParameter.CONNECTOR_HEIGHT, want.B, direct);
			}
		}
		Func<bool> good = () => Same(Read(End(f, k)), want) && keep.All((KeyValuePair<int, Dim> x) => Same(Read(End(f, x.Key)), x.Value));
		if (direct.Count > 0 && Try(doc, f, () => direct.All((Tuple<Definition, double> d) => Put(f, d.Item1, d.Item2)), good))
		{
			return true;
		}
		if (want.Round)
		{
			foreach (Parameter item in (from Parameter x in f.Parameters
				where x.StorageType == StorageType.Double && !x.IsReadOnly
				select x).ToList())
			{
				double num = item.AsDouble();
				double set = ((Math.Abs(num - dim.A) < 0.0005) ? want.A : ((Math.Abs(num - 2.0 * dim.A) < 0.0005) ? (2.0 * want.A) : 0.0));
				Definition def = item.Definition;
				if (set > 0.0 && Try(doc, f, () => Put(f, def, set), good))
				{
					return true;
				}
			}
		}
		foreach (ElementId familySymbolId in f.Symbol.Family.GetFamilySymbolIds())
		{
			if (familySymbolId == f.GetTypeId())
			{
				continue;
			}
			Element element = doc.GetElement(familySymbolId);
			if (TypeFits(element, want, direct))
			{
				ElementId typeId = familySymbolId;
				if (Try(doc, f, delegate
				{
					f.ChangeTypeId(typeId);
					return true;
				}, good))
				{
					return true;
				}
			}
		}
		return false;
	}

	private static bool TypeFits(Element type, Dim want, List<Tuple<Definition, double>> direct)
	{
		List<Parameter> list = direct.Select((Tuple<Definition, double> d) => type.get_Parameter(d.Item1)).ToList();
		if (list.Count > 0 && list.All((Parameter p) => p != null))
		{
			return list.Zip(direct, (Parameter p, Tuple<Definition, double> d) => Math.Abs(p.AsDouble() - d.Item2) < 0.0005).All((bool x) => x);
		}
		double[] source = (want.Round ? new double[1] { want.A * 2.0 } : new double[2] { want.A, want.B });
		List<double> all = (from Parameter p in type.Parameters
			where p.StorageType == StorageType.Double
			select p.AsDouble()).ToList();
		return source.All((double s) => all.Any((double v) => Math.Abs(v - s) < 0.0005));
	}

	private static void Link(Autodesk.Revit.DB.Document doc, MEPFamilyConnectorInfo info, BuiltInParameter bip, double value, List<Tuple<Definition, double>> to)
	{
		try
		{
			if (doc.GetElement(info.GetAssociateFamilyParameterId(new ElementId(bip))) is ParameterElement parameterElement)
			{
				to.Add(Tuple.Create((Definition)parameterElement.GetDefinition(), value));
			}
		}
		catch (Autodesk.Revit.Exceptions.ApplicationException)
		{
		}
	}

	private static bool Put(Element e, Definition d, double v)
	{
		Parameter parameter = e.get_Parameter(d);
		if (parameter != null && !parameter.IsReadOnly)
		{
			if (!(Math.Abs(parameter.AsDouble() - v) < 1E-09))
			{
				return parameter.Set(v);
			}
			return true;
		}
		return false;
	}

	private static bool Try(Autodesk.Revit.DB.Document doc, Element e, Func<bool> change, Func<bool> good)
	{
		int num = Open(e);
		using (SubTransaction subTransaction = new SubTransaction(doc))
		{
			subTransaction.Start();
			try
			{
				if (change())
				{
					doc.Regenerate();
					if (e.IsValidObject && Open(e) <= num && Touching(e) && good())
					{
						subTransaction.Commit();
						return true;
					}
				}
			}
			catch (Exception)
			{
			}
			if (subTransaction.HasStarted() && !subTransaction.HasEnded())
			{
				subTransaction.RollBack();
			}
		}
		doc.Regenerate();
		return false;
	}

	private static void DropReducer(Autodesk.Revit.DB.Document doc, FamilyInstance f, int k)
	{
		Connector connector = Other(End(f, k));
		if (connector == null || Part(connector.Owner) != PartType.Transition)
		{
			return;
		}
		Connector connector2 = Through(connector);
		if (connector2 == null)
		{
			return;
		}
		Duct duct = connector2.Owner as Duct;
		LocationCurve locationCurve = ((duct == null) ? null : (duct.Location as LocationCurve));
		if (locationCurve == null || !(locationCurve.Curve is Line))
		{
			return;
		}
		int id = connector2.Id;
		XYZ origin = connector2.Origin;
		XYZ basisZ = End(f, k).CoordinateSystem.BasisZ;
		XYZ xYZ = origin - End(f, k).Origin;
		if ((xYZ - basisZ * xYZ.DotProduct(basisZ)).GetLength() > 0.001)
		{
			return;
		}
		ElementId id2 = connector.Owner.Id;
		using (SubTransaction subTransaction = new SubTransaction(doc))
		{
			subTransaction.Start();
			try
			{
				doc.Delete(id2);
				doc.Regenerate();
				XYZ origin2 = End(f, k).Origin;
				XYZ endPoint = locationCurve.Curve.GetEndPoint(0);
				XYZ endPoint2 = locationCurve.Curve.GetEndPoint(1);
				locationCurve.Curve = ((endPoint.DistanceTo(origin) < endPoint2.DistanceTo(origin)) ? Line.CreateBound(origin2, endPoint2) : Line.CreateBound(endPoint, origin2));
				doc.Regenerate();
				End(f, k).ConnectTo(End(duct, id));
				doc.Regenerate();
				if (End(f, k).IsConnected && Touching(f))
				{
					subTransaction.Commit();
					return;
				}
			}
			catch (Exception)
			{
			}
			if (subTransaction.HasStarted() && !subTransaction.HasEnded())
			{
				subTransaction.RollBack();
			}
		}
		doc.Regenerate();
	}

	public static FamilyInstance Tee(Autodesk.Revit.Creation.Document create, Connector a, Connector b, Connector c)
	{
		Autodesk.Revit.DB.Document document = a.Owner.Document;
		XYZ x = Cross(a, c);
		List<Arm> list = new Connector[3] { a, b, c }.Select((Connector k) => ArmOf(k, x)).ToList();
		if (list.Any((Arm m) => m == null))
		{
			return create.NewTeeFitting(a, b, c);
		}
		FamilyInstance familyInstance = Build(document, create, list, x, slide: false, compact: false) ?? Build(document, create, list, x, slide: true, compact: false) ?? Build(document, create, list, x, slide: true, compact: true);
		if (familyInstance == null)
		{
			throw new System.InvalidOperationException("Pas assez de place pour ce té.");
		}
		return familyInstance;
	}

	private static Arm ArmOf(Connector k, XYZ x)
	{
		Duct duct = k.Owner as Duct;
		LocationCurve locationCurve = ((duct == null) ? null : (duct.Location as LocationCurve));
		Connector connector = ((duct == null) ? null : Ends(duct).FirstOrDefault((Connector e) => e.Id != k.Id));
		if (connector == null || !(locationCurve.Curve is Line))
		{
			return null;
		}
		Arm arm = new Arm();
		arm.Duct = duct;
		arm.Near = k.Id;
		arm.Far = connector.Id;
		arm.Out = connector.CoordinateSystem.BasisZ;
		return arm;
	}

	private static FamilyInstance Build(Autodesk.Revit.DB.Document doc, Autodesk.Revit.Creation.Document create, List<Arm> arms, XYZ x, bool slide, bool compact)
	{
		using (SubTransaction subTransaction = new SubTransaction(doc))
		{
			subTransaction.Start();
			try
			{
				XYZ[] array = new XYZ[3];
				Tuple<ElementId, int>[] array2 = new Tuple<ElementId, int>[3];
				if (slide)
				{
					if (compact)
					{
						foreach (Arm arm in arms)
						{
							Connector connector = Other(End(arm.Duct, arm.Far));
							if (connector != null && Part(connector.Owner) == PartType.Tee)
							{
								Shorten(doc, (FamilyInstance)connector.Owner);
							}
						}
					}
					for (int i = 0; i < 3; i++)
					{
						Connector connector2 = End(arms[i].Duct, arms[i].Far);
						Connector connector3 = Other(connector2);
						array[i] = connector2.Origin;
						if (connector3 != null)
						{
							array2[i] = Tuple.Create(connector3.Owner.Id, connector3.Id);
							connector2.DisconnectFrom(connector3);
						}
						MoveEnd(doc, arms[i], connector2.Origin + arms[i].Out * 20.0);
					}
				}
				FamilyInstance familyInstance = create.NewTeeFitting(End(arms[0].Duct, arms[0].Near), End(arms[1].Duct, arms[1].Near), End(arms[2].Duct, arms[2].Near));
				doc.Regenerate();
				if (slide)
				{
					if (compact && !Shorten(doc, familyInstance))
					{
						throw new System.InvalidOperationException();
					}
					for (int j = 0; j < 3; j++)
					{
						XYZ origin = End(arms[j].Duct, arms[j].Near).Origin;
						bool flag = (array[j] - origin).DotProduct(arms[j].Out) > 0.09842519685039369;
						if (!flag && array2[j] != null)
						{
							throw new System.InvalidOperationException();
						}
						MoveEnd(doc, arms[j], flag ? array[j] : (origin + arms[j].Out * 0.09842519685039369 * 2.0));
						if (array2[j] != null)
						{
							End(arms[j].Duct, arms[j].Far).ConnectTo(End(doc.GetElement(array2[j].Item1), array2[j].Item2));
						}
					}
					doc.Regenerate();
				}
				if (Ends(familyInstance).All((Connector k) => k.IsConnected) && Touching(familyInstance) && arms.All((Arm m) => (End(m.Duct, m.Far).Origin - End(m.Duct, m.Near).Origin).DotProduct(m.Out) > 45.0 / 508.0 && (End(m.Duct, m.Near).Origin - x).DotProduct(m.Out) > 0.0))
				{
					subTransaction.Commit();
					return familyInstance;
				}
			}
			catch (Exception)
			{
			}
			if (subTransaction.HasStarted() && !subTransaction.HasEnded())
			{
				subTransaction.RollBack();
			}
		}
		doc.Regenerate();
		return null;
	}

	private static void MoveEnd(Autodesk.Revit.DB.Document doc, Arm m, XYZ to)
	{
		LocationCurve locationCurve = (LocationCurve)m.Duct.Location;
		XYZ endPoint = locationCurve.Curve.GetEndPoint(0);
		XYZ endPoint2 = locationCurve.Curve.GetEndPoint(1);
		XYZ origin = End(m.Duct, m.Far).Origin;
		locationCurve.Curve = ((endPoint.DistanceTo(origin) < endPoint2.DistanceTo(origin)) ? Line.CreateBound(to, endPoint2) : Line.CreateBound(endPoint, to));
		doc.Regenerate();
	}

	private static bool Shorten(Autodesk.Revit.DB.Document doc, FamilyInstance f)
	{
		List<Connector> ends = Ends(f).ToList();
		if (ends.Count != 3 || ends.Any((Connector c) => c.Shape != ConnectorProfileType.Round))
		{
			return false;
		}
		List<Connector> list = ends.OrderBy((Connector c) => ends.Min((Connector o) => o.CoordinateSystem.BasisZ.DotProduct(c.CoordinateSystem.BasisZ))).ToList();
		XYZ x = Cross(list[0], list[2]);
		double want = ends.Max((Connector c) => c.Radius) + 0.49212598425196846;
		Func<double> length = () => Ends(f).Max((Connector c) => c.Origin.DistanceTo(x));
		double num = length();
		if (num <= want + 0.0005)
		{
			return true;
		}
		Dictionary<int, Dim> sizes = ends.ToDictionary((Connector c) => c.Id, (Connector c) => Read(c));
		foreach (Parameter item in (from Parameter q in f.Parameters
			where q.StorageType == StorageType.Double && !q.IsReadOnly && IdValue(q.Id) > 0
			select q).ToList())
		{
			double num2 = item.AsDouble();
			if (num2 == 0.0 || !(Math.Abs(num2 - num) > 0.0005))
			{
				Definition def = item.Definition;
				if (Try(doc, f, () => Put(f, def, want), () => Math.Abs(length() - want) < 0.003 && sizes.All((KeyValuePair<int, Dim> s) => Same(Read(End(f, s.Key)), s.Value))))
				{
					return true;
				}
			}
		}
		return false;
	}

	private static XYZ Cross(Connector a, Connector c)
	{
		XYZ basisZ = a.CoordinateSystem.BasisZ;
		XYZ basisZ2 = c.CoordinateSystem.BasisZ;
		XYZ xYZ = a.Origin - c.Origin;
		double num = basisZ.DotProduct(basisZ2);
		return c.Origin + basisZ2 * ((xYZ.DotProduct(basisZ2) - num * xYZ.DotProduct(basisZ)) / (1.0 - num * num));
	}

	private static bool Is(Element e, BuiltInCategory cat)
	{
		if (e.Category != null)
		{
			return e.Category.Id == new ElementId(cat);
		}
		return false;
	}

	private static PartType Part(Element e)
	{
		return ((!(e is FamilyInstance familyInstance)) ? null : (familyInstance.MEPModel as MechanicalFitting))?.PartType ?? PartType.Undefined;
	}

	private static IEnumerable<Connector> Ends(Element e)
	{
		MEPCurve mEPCurve = e as MEPCurve;
		FamilyInstance familyInstance = e as FamilyInstance;
		ConnectorManager connectorManager = ((mEPCurve != null) ? mEPCurve.ConnectorManager : ((familyInstance != null && familyInstance.MEPModel != null) ? familyInstance.MEPModel.ConnectorManager : null));
		if (connectorManager == null)
		{
			return new Connector[0];
		}
		return (from Connector c in connectorManager.Connectors
			where c.Domain == Domain.DomainHvac && c.ConnectorType == ConnectorType.End
			select c).ToList();
	}

	private static Connector End(Element e, int id)
	{
		return Ends(e).First((Connector c) => c.Id == id);
	}

	private static Connector Other(Connector c)
	{
		if (!c.IsConnected)
		{
			return null;
		}
		return c.AllRefs.Cast<Connector>().FirstOrDefault((Connector r) => r.Owner != null && r.Owner.Id != c.Owner.Id && r.Domain == Domain.DomainHvac && r.ConnectorType == ConnectorType.End);
	}

	private static Connector Through(Connector c)
	{
		Connector connector = Ends(c.Owner).FirstOrDefault((Connector x) => x.Id != c.Id);
		if (connector != null)
		{
			return Other(connector);
		}
		return null;
	}

	private static Dim Read(Connector c)
	{
		if (c.Shape == ConnectorProfileType.Round)
		{
			Dim dim = new Dim();
			dim.Round = true;
			dim.A = c.Radius;
			return dim;
		}
		Dim dim2 = new Dim();
		dim2.A = c.Width;
		dim2.B = c.Height;
		return dim2;
	}

	private static Dim Facing(Connector c, Connector far)
	{
		Dim dim = Read(far);
		if (dim.Round || !(Math.Abs(c.CoordinateSystem.BasisX.DotProduct(far.CoordinateSystem.BasisX)) < 0.5))
		{
			return dim;
		}
		Dim dim2 = new Dim();
		dim2.A = dim.B;
		dim2.B = dim.A;
		return dim2;
	}

	private static bool Same(Dim x, Dim y)
	{
		if (x.Round == y.Round && Math.Abs(x.A - y.A) < 0.0005)
		{
			return Math.Abs(x.B - y.B) < 0.0005;
		}
		return false;
	}

	private static bool Fits(Connector c, Connector r)
	{
		Dim dim = Read(c);
		Dim dim2 = Read(r);
		if (!Same(dim, dim2))
		{
			if (!dim.Round && !dim2.Round && Math.Abs(dim.A - dim2.B) < 0.0005)
			{
				return Math.Abs(dim.B - dim2.A) < 0.0005;
			}
			return false;
		}
		return true;
	}

	private static bool Matches(Element e)
	{
		return Ends(e).All((Connector c) => Other(c) == null || Fits(c, Other(c)));
	}

	private static bool Touching(Element e)
	{
		return Ends(e).All((Connector c) => Other(c) == null || Other(c).Origin.DistanceTo(c.Origin) < 0.003);
	}

	private static int Open(Element e)
	{
		return Ends(e).Count((Connector c) => !c.IsConnected);
	}

	// ElementId.IntegerValue n'existe plus dans l'API Revit 2026 (remplacé par Value, 2024+).
	private static long IdValue(ElementId id)
	{
#if REVIT2024_OR_GREATER
		return id.Value;
#else
		return id.IntegerValue;
#endif
	}
}
