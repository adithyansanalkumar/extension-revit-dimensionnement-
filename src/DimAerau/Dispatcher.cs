using System;
using System.Collections.Concurrent;
using Autodesk.Revit.UI;

namespace DimAerau;

internal class Dispatcher : IExternalEventHandler
{
	private readonly ConcurrentQueue<Action<UIApplication>> _queue = new ConcurrentQueue<Action<UIApplication>>();

	private readonly ExternalEvent _event;

	public Dispatcher()
	{
		_event = ExternalEvent.Create(this);
	}

	public void Run(Action<UIApplication> action)
	{
		_queue.Enqueue(action);
		_event.Raise();
	}

	public void Execute(UIApplication app)
	{
		Action<UIApplication> result;
		while (_queue.TryDequeue(out result))
		{
			result(app);
		}
	}

	public string GetName()
	{
		return "DIM Aérau";
	}
}
