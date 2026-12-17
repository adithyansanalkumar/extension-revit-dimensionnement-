using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;

namespace DimAerau;

internal static class Json
{
	public static string Write(object o)
	{
		if (o == null)
		{
			return "null";
		}
		using MemoryStream memoryStream = new MemoryStream();
		new DataContractJsonSerializer(o.GetType()).WriteObject((Stream)memoryStream, o);
		return Encoding.UTF8.GetString(memoryStream.ToArray());
	}

	public static T Read<T>(string s)
	{
		using MemoryStream stream = new MemoryStream(Encoding.UTF8.GetBytes(s));
		return (T)new DataContractJsonSerializer(typeof(T)).ReadObject((Stream)stream);
	}
}
