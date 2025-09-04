using Nbt;
using System.Collections;

if (args.Length < 1)
{
	Console.WriteLine("""
Usage:
	Print:
		NbtToolset <file>
	Read Value:
		NbtToolset <file> <key>
	Write Value:
		NbtToolset <file> <key> <new value> [type]
""");
	return;
}

string GetTypeString(Type type)
{
	if (type == typeof(CompoundNbtElement))
	{
		return "Compound";
	}
	if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>))
	{
		var underlying = type.GetGenericArguments()[0];
		return type.Name.Replace("`1", "<" + GetTypeString(underlying) + ">");
	}
	return type.Name;
}

void PrintValue(object value, int level)
{
	if (value is CompoundNbtElement comp)
	{
		Console.WriteLine();
		foreach (var item in comp)
		{
			Console.Write($"{new string('\t', level)}");
			Console.Write($"{item.Key} | {GetTypeString(item.Value.GetType())} | ");
			PrintValue(item.Value, level + 1);
		}
	}
	else if (value is IList list && value.GetType().IsGenericType)
	{
		Console.WriteLine();
		// Console.WriteLine($"List<{GetTypeString(value.GetType().GetGenericArguments()[0])}>:");
		// Console.WriteLine($"{new string('\t', level)}:");
		foreach (var item in list)
		{
			Console.Write($"{new string('\t', level)}");
			PrintValue(item, level + 1);
		}
	}
	else
	{
		Console.WriteLine($"{value}");
	}
}

var fileName = args[0];
var key = args.Length >= 2 ? args[1] : null;
// Console.WriteLine("Opening " + fileName);
using var file = File.Open(fileName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);

var nbtDocument = new NbtDocument(file);
var root = nbtDocument.RootCompound;

Type? originalType = null;
if (args.Length == 1)
{
	PrintValue(root, 0);
	Console.WriteLine("=== END ===");
}
else
{
	if (key == null)
	{
		throw new Exception(); // make it not nullable down the road
	}
	if (!root.ContainsKey(key))
	{
		Console.WriteLine($"Key '{key}' not found in root compound.");
	}
	else
	{
		var value = root[key];
		Console.WriteLine(value);
		Console.WriteLine(GetTypeString(originalType = value.GetType()));
	}
}

// Serializer consistency test
var ms = new MemoryStream();
nbtDocument.WriteTo(ms);
var original = File.ReadAllBytes(fileName);
var serialized = ms.ToArray();

if ( original.Length != serialized.Length)
{
	throw new Exception($"Can't serialize to exact same state - length missmatch. Expected {original.Length} Actual {serialized.Length}");
}
for (int i = 0, m = original.Length; i < m; i++)
{
	if (original[i] != serialized[i])
	{
		throw new Exception($"Can't serialize to exact same state - byte missmatch at pos #{i}. Expected {original[i]} Actual {serialized[i]}");
	}
}

if (args.Length >= 3)
{
	if (key == null)
	{
		throw new Exception(); // make it not nullable down the road
	}

	// we are here only if consistency check passed
	var newStringValue = args[2];

	Type targetType;
	if (args.Length < 4)
	{
		if (originalType == null)
		{
			Console.WriteLine("Cannot set new value without specifying the type");
			return;
		}
		targetType = originalType;
	}
	else
	{
		var typeName = args[3];
		targetType = typeName switch
		{
			"byte" => typeof(byte),
			"sbyte" => typeof(sbyte),
			"short" => typeof(short),
			"ushort" => typeof(ushort),
			"int" => typeof(int),
			"uint" => typeof(uint),
			"long" => typeof(long),
			"ulong" => typeof(ulong),
			"float" => typeof(float),
			"double" => typeof(double),
			"string" => typeof(string),
			_ => throw new Exception("Unsupported type: " + typeName)
		};
		if (originalType != null && originalType != targetType)
		{
			Console.WriteLine($"Warning: original type was {GetTypeString(originalType)}, but you are changing to {GetTypeString(targetType)}");
		}
	}

	var newValue = Convert.ChangeType(newStringValue, targetType);
	root[key] = newValue;

	using var file2 = File.Open(fileName, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
	file2.Position = 0;
	nbtDocument.WriteTo(file2);
	file2.Flush();
	Console.WriteLine("Updated to " + newValue);
}
