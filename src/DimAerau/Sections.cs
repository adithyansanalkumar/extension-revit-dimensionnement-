using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.UI;

namespace DimAerau;

internal static class Sections
{
	private class FailureLog : IFailuresPreprocessor
	{
		public readonly List<string> Texts = new List<string>();

		public readonly List<Problem> Problems = new List<Problem>();

		public HashSet<string> Sent;

		public List<Part> Parts = new List<Part>();

		private IEnumerable<string> Guilty(Document doc, IEnumerable<ElementId> failing)
		{
			List<Element> source = (from e in failing.Select(doc.GetElement)
				where e != null
				select e).ToList();
			List<string> list = (from e in source
				select Origin(e.UniqueId) into x
				where x != null
				select x).ToList();
			if (list.Count > 0)
			{
				return list.Distinct();
			}
			return (from r in source.SelectMany(Reseau.Connectors).SelectMany(Reseau.Linked)
				select Origin(r.Owner.UniqueId) into x
				where x != null
				select x).Distinct();
			string Origin(string id)
			{
				object obj = Parts.FirstOrDefault((Part p) => p.now == id)?.id;
				if (obj == null)
				{
					if (!Sent.Contains(id))
					{
						return null;
					}
					obj = id;
				}
				return (string)obj;
			}
		}

		public FailureProcessingResult PreprocessFailures(FailuresAccessor f)
		{
			bool flag = false;
			foreach (FailureMessageAccessor m in f.GetFailureMessages())
			{
				Texts.Add(m.GetDescriptionText());
				if (m.GetSeverity() == FailureSeverity.Warning)
				{
					f.DeleteWarning(m);
					continue;
				}
				flag = true;
				Problems.AddRange(from id in Guilty(f.GetDocument(), m.GetFailingElementIds().Concat(m.GetAdditionalElementIds()))
					select new Problem
					{
						id = id,
						text = m.GetDescriptionText()
					});
			}
			if (!flag)
			{
				return FailureProcessingResult.Continue;
			}
			return FailureProcessingResult.ProceedWithRollBack;
		}
	}

	private const double Mm = 304.8;

	private static ConnectorProfileType Shape(Element e)
	{
		if (!(e is FlexDuct flexDuct))
		{
			return ((Duct)e).DuctType.Shape;
		}
		return flexDuct.FlexDuctType.Shape;
	}

	private static Size SizeOf(Element e)
	{
		if (Shape(e) != ConnectorProfileType.Round)
		{
			return new Size
			{
				id = e.UniqueId,
				a = P(BuiltInParameter.RBS_CURVE_WIDTH_PARAM),
				b = P(BuiltInParameter.RBS_CURVE_HEIGHT_PARAM)
			};
		}
		return new Size
		{
			id = e.UniqueId,
			a = P(BuiltInParameter.RBS_CURVE_DIAMETER_PARAM)
		};
		double P(BuiltInParameter p)
		{
			return Math.Round((e.get_Parameter(p)?.AsDouble() ?? 0.0) * 304.8, 1);
		}
	}

	public static Size[] Read(Document doc, string[] ids)
	{
		return (from e in (ids ?? new string[0]).Select(doc.GetElement)
			where e != null && Reseau.IsDuct(e)
			select e).Select(SizeOf).ToArray();
	}

	public static object Show(UIDocument uidoc, string[] ids)
	{
		List<ElementId> list = (from e in ids.Select(uidoc.Document.GetElement)
			where e != null
			select e.Id).ToList();
		if (list.Count == 0)
		{
			throw new InvalidOperationException("Ces gaines ne sont pas dans la maquette active.");
		}
		uidoc.Selection.SetElementIds(list);
		uidoc.ShowElements(list);
		return list.Count;
	}

	public static LinkInfo Link(Document doc, ICollection<ElementId> selection)
	{
		List<Element> list = selection.Select(doc.GetElement).Where(Reseau.IsDuct).ToList();
		if (list.Count == 0)
		{
			throw new InvalidOperationException("Sélectionne d'abord une ou plusieurs gaines dans Revit.");
		}
		List<Size> sizes = list.Select(SizeOf).ToList();
		if (sizes.Any((Size s) => s.a != sizes[0].a || s.b != sizes[0].b))
		{
			throw new InvalidOperationException("Les gaines sélectionnées n'ont pas la même section.");
		}
		return new LinkInfo
		{
			ids = sizes.Select((Size s) => s.id).ToArray(),
			a = sizes[0].a,
			b = sizes[0].b,
			q = Math.Round(list.Max((Element d) => d.get_Parameter(BuiltInParameter.RBS_DUCT_FLOW_PARAM)?.AsDouble() ?? 0.0) * Math.Pow(0.3048, 3.0) * 3600.0),
			l = Math.Round(list.Sum((Element d) => d.get_Parameter(BuiltInParameter.CURVE_ELEM_LENGTH)?.AsDouble() ?? 0.0) * 0.3048, 2)
		};
	}

	public static ApplyResult Apply(Document doc, Size[] items)
	{
		ApplyResult applyResult = null;
		ApplyResult applyResult2 = null;
		var array = new[]
		{
			new
			{
				cut = true,
				rebuild = true
			},
			new
			{
				cut = false,
				rebuild = true
			},
			new
			{
				cut = false,
				rebuild = false
			}
		};
		foreach (var anon in array)
		{
			Raccords w = new Raccords(doc, items, anon.cut, anon.rebuild);
			applyResult2 = Try(doc, items, w, anon.rebuild);
			if (applyResult2.ok)
			{
				return applyResult2;
			}
			applyResult = applyResult ?? applyResult2;
		}
		if (applyResult2.problems.Length == 0)
		{
			return applyResult;
		}
		return applyResult2;
	}

	private static ApplyResult Try(Document doc, Size[] items, Raccords w, bool rebuild)
	{
		FailureLog failureLog = new FailureLog
		{
			Sent = new HashSet<string>(items.Select((Size x) => x.id))
		};
		int num = Open(doc);
		int num2;
		bool flag;
		using (Transaction transaction = new Transaction(doc, "DIM Aérau : sections de gaine"))
		{
			transaction.Start();
			transaction.SetFailureHandlingOptions(transaction.GetFailureHandlingOptions().SetFailuresPreprocessor(failureLog).SetClearAfterRollback(bFlag: true));
			w.Run();
			failureLog.Parts = w.Parts;
			doc.Regenerate();
			num2 = Math.Max(0, Open(doc) - num);
			if (rebuild && num2 > 0)
			{
				transaction.RollBack();
				flag = false;
			}
			else
			{
				flag = transaction.Commit() == TransactionStatus.Committed;
			}
		}
		List<Problem> problems = w.Problems.Concat(failureLog.Problems).ToList();
		Element[] source = Ducts(flag ? w.Parts.Select((Part p) => p.now) : items.Select((Size x) => x.id));
		Size[] array = Read(doc, source.Select((Element d) => d.UniqueId).ToArray());
		List<string> list = (from x in failureLog.Texts.Distinct()
			where problems.All((Problem p) => p.text != x)
			select x).ToList();
		if (flag)
		{
			foreach (Size it in items)
			{
				string now = w.Parts.FirstOrDefault((Part p) => p.id == it.id && p.cut == it.cut)?.now;
				Size size = array.FirstOrDefault((Size x) => x.id == now);
				if (size != null && (Math.Abs(size.a - it.a) > 0.5 || Math.Abs(size.b - it.b) > 0.5) && problems.All((Problem p) => p.id != now))
				{
					problems.Add(new Problem
					{
						id = now,
						text = "Pas assez de place pour une réduction, ou taille refusée par Revit : cette partie garde la section de la gaine."
					});
				}
			}
			if (!rebuild)
			{
				list.Insert(0, "Revit n'a pas pu refaire les coudes et les tés. Les anciens raccords restent, avec des réductions de chaque côté.");
			}
			else if (w.Kept > 0)
			{
				list.Insert(0, w.Kept + " raccord(s) gardé(s) : raccordés à autre chose qu'une gaine, ou refusés par Revit. Contrôle leur taille.");
			}
		}
		return new ApplyResult
		{
			ok = flag,
			sizes = array,
			problems = problems.ToArray(),
			warnings = list.ToArray(),
			lost = (flag ? num2 : 0),
			parts = (flag ? w.Parts.ToArray() : new Part[0]),
			cuts = (flag ? w.Cuts : 0)
		};
		Element[] Ducts(IEnumerable<string> ids)
		{
			return (from e in ids.Distinct().Select(doc.GetElement)
				where e != null && Reseau.IsDuct(e)
				select e).ToArray();
		}
	}

	internal static void Resize(Document doc, Element e, Size it)
	{
		if (!(it.a > 0.0) || it.b < 0.0)
		{
			throw new InvalidOperationException("Dimension a ou D absente.");
		}
		bool flag = it.b <= 0.0;
		if (flag != (Shape(e) == ConnectorProfileType.Round))
		{
			if (!(e is Duct))
			{
				throw new InvalidOperationException("Une gaine flexible ne peut pas changer de forme.");
			}
			ConnectorProfileType want = ((!flag) ? ConnectorProfileType.Rectangular : ConnectorProfileType.Round);
			Dictionary<ElementId, int> used = (from d in new FilteredElementCollector(doc).OfClass(typeof(Duct))
				group d by d.GetTypeId()).ToDictionary((IGrouping<ElementId, Element> g) => g.Key, (IGrouping<ElementId, Element> g) => g.Count());
			int value;
			DuctType ductType = (from DuctType x in new FilteredElementCollector(doc).OfClass(typeof(DuctType))
				where x.Shape == want
				orderby used.TryGetValue(x.Id, out value) ? value : 0 descending
				select x).FirstOrDefault() ?? throw new InvalidOperationException(flag ? "Aucun type de gaine circulaire dans la maquette." : "Aucun type de gaine rectangulaire dans la maquette.");
			e.ChangeTypeId(ductType.Id);
			doc.Regenerate();
		}
		if (flag)
		{
			Set(e, BuiltInParameter.RBS_CURVE_DIAMETER_PARAM, it.a);
			return;
		}
		Set(e, BuiltInParameter.RBS_CURVE_WIDTH_PARAM, it.a);
		Set(e, BuiltInParameter.RBS_CURVE_HEIGHT_PARAM, it.b);
	}

	private static void Set(Element e, BuiltInParameter id, double mm)
	{
		Parameter parameter = e.get_Parameter(id);
		if (parameter == null || parameter.IsReadOnly)
		{
			throw new InvalidOperationException("Dimension verrouillée dans Revit.");
		}
		if (!parameter.Set(mm / 304.8))
		{
			throw new InvalidOperationException("Revit refuse cette dimension.");
		}
	}

	private static int Open(Document doc)
	{
		return new FilteredElementCollector(doc).WhereElementIsNotElementType().WherePasses(new ElementMulticategoryFilter(new BuiltInCategory[6]
		{
			BuiltInCategory.OST_DuctCurves,
			BuiltInCategory.OST_FlexDuctCurves,
			BuiltInCategory.OST_DuctFitting,
			BuiltInCategory.OST_DuctAccessory,
			BuiltInCategory.OST_DuctTerminal,
			BuiltInCategory.OST_MechanicalEquipment
		})).Sum((Element e) => Reseau.Connectors(e).Count((Connector c) => c.Domain == Domain.DomainHvac && c.ConnectorType == ConnectorType.End && !c.IsConnected));
	}
}
