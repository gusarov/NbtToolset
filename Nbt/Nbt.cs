// * Little Endian!!
// * There is a variant of encoding with VarInt for Int and Long but NOT for byte,short,float,double! Protobuf Spec! It can be used for list and string lengths (Even though it says short for string length, so for varint it is updated)

// === DESIGN DECISIONS ===
// * ArrayList - a List is represented as ArrayList, because it should be completely clear and different from e.g. List<int>. What is List<int> in Nbt? Is it a List of Int32 or Int-List? It raises confusion and can potentially break on serialization (change type), so instead the Nbt List will be represented as ArrayList
// * Byte-List, Int-List, Long-List, Long-List will be represented as int[] array. So far I do not see it's usage at all in Bedrock, so it is just to satisfy specification. It also helps to avoid confusion with List<int>.
// * Both those decisions keeps api evolution open if List<T> will be preferred for List. It might be dangerous to use List<int> for List because Int-List and Long-List are new codes in Nbt spec, it was added so it might want to be mapped to List<int> instead...
// * A counter-argument is that List<int> is more natural to use and the Nbt List assumes one type, not heterogenous list.
// * Another option is to wrap it up to NbtElement and keep actual type, but this does not sound very convenient to use.
// * Ok, new concern - both Int-List and List could be empty, while List still need to know it's elements type. This is not possible with ArrayList. So from now on I'll use List<T> for List.
// * List of Lists is going to be ArrayList(ArrayList(List<T>)) - it is too complex to deserialize otherwise. This was never observed in level.dat anyway.
// * Another proove found, the Nbt Studio displays Int-List it as array, not a list

using System;
using System.Buffers;
using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Xml;

namespace Nbt;

internal enum TypeId : byte
{
	Unknown = 0x00, // Also End Of Compound
	Byte = 0x01,
	Short = 0x02,
	Int = 0x03,
	Long = 0x04,
	Float = 0x05,
	Double = 0x06,
	ByteList = 0x07,
	String = 0x08, // Prefixed with a Short length (VarInt variant exists)
	List = 0x09, // This is a typed list, must read elements type first, then the Int32 size
	Compound = 0x0A, // 1) Element Type 2) Name String 3) Value || OR type=0 means end of compound
	IntList = 0x0B,
	LongList = 0x0C,
}

public class NbtDocument
{
	static UTF8Encoding _noBomEncoding = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false);

	private readonly BinaryReader _binaryReader;

	public int Version { get; set; }
	public int Size { get; private set; }

	string? _rootName;
	public string RootName
	{
		get
		{
			if (_rootName == null)
			{
				_ = RootElement; // force read
			}
			return _rootName ??= string.Empty;
		}
	}

	public NbtDocument()
	{
		_binaryReader = null!; // we never going to call reads because assigning _rootElement
		Version = 8; // supposed to be default according to spec
		Size = 0; // well be updated anyway
		_rootName = string.Empty;
		_rootElement = new CompoundNbtElement();
	}

	public NbtDocument(Stream stream)
		: this(new BinaryReader(stream))
	{
	}

	private NbtDocument(BinaryReader binaryReader)
	{
		_binaryReader = binaryReader;
		Version = _binaryReader.ReadInt32();
		Size = _binaryReader.ReadInt32();
	}

	object? _rootElement;

	public object RootElement
	{
		get
		{
			return _rootElement ??= ReadElement();
		}
	}

	public CompoundNbtElement RootCompound
	{
		get
		{
			return (CompoundNbtElement)RootElement;
		}
	}

	private string ReadString()
	{
		var length = _binaryReader.ReadInt16(); // note there could be varbinary mode!
		if (length == 0)
		{
			return string.Empty;
		}
		Span<byte> buffer = stackalloc byte[length]; // it is short, 64k is safe on stack, no need to rent buffer
		int totalCnt = 0;
		do
		{
			var cnt = _binaryReader.BaseStream.Read(buffer[totalCnt..]); // underlying string might be split into multiple buffer hits
			if (cnt == 0)
			{
				throw new Exception("Could not read the full string");
			}
			totalCnt += cnt;
		}
		while (totalCnt < length);
		return System.Text.Encoding.UTF8.GetString(buffer); // this works both with BOM and without, so it is not _noBomEncoding
	}

	object ReadPrimitive(TypeId typeId)
	{
		switch (typeId)
		{
			case TypeId.Byte:
				return _binaryReader.ReadByte();
			case TypeId.Short:
				return _binaryReader.ReadInt16();
			case TypeId.Int:
				return _binaryReader.ReadInt32();
			case TypeId.Long:
				return _binaryReader.ReadInt64();
			case TypeId.Float:
				return _binaryReader.ReadSingle();
			case TypeId.Double:
				return _binaryReader.ReadDouble();
			case TypeId.String:
				return ReadString();
		}
		throw new ArgumentOutOfRangeException($"TypeId {typeId} is not a primitive");
	}

	private object ReadElement(TypeId? elementTypeId = null)
	{
		var typeId = elementTypeId ?? (TypeId) _binaryReader.ReadByte();
		switch (typeId)
		{
			case TypeId.Unknown:
				throw new Exception("Zero TypeId is not expected here");
			case TypeId.Byte:
			case TypeId.Short:
			case TypeId.Int:
			case TypeId.Long:
			case TypeId.Float:
			case TypeId.Double:
			case TypeId.String:
				return ReadPrimitive(typeId);
			case TypeId.ByteList: // see design decisions why it is array
			{
				var count = _binaryReader.ReadInt32();
				var array = new byte[count];
				for (int i = 0; i < count; i++)
				{
					array[i] = _binaryReader.ReadByte();
				}
				return array;
			}
			case TypeId.List:
			{
				var elementsTypeId = (TypeId)_binaryReader.ReadByte();
				var count = _binaryReader.ReadInt32();
				IList list = elementsTypeId switch
				{
					TypeId.Int => new List<int>(count),
					TypeId.String => new List<string>(count),
					TypeId.List => new ArrayList(count), // List of Lists is ArrayList, never nested generic... It is too complex otherwise
					_ => (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(GetTypeFromTypeId(elementsTypeId)), [count])!
				};
				for (int i = 0; i < count; i++)
				{
					list.Add(ReadElement(elementsTypeId));
				}
				return list;
			}
			case TypeId.Compound:
			{
				var element = new CompoundNbtElement();
				if (elementTypeId == null)
				{
					// read root name only for root compound! (That's pretty bad design IMHO, why it should be different... Especially considering that it is not really used)
					_rootName = ReadString();
				}
				while (true)
				{
					var propertyType = (TypeId) _binaryReader.ReadByte();
					if (propertyType == 0) // End Of Compound
					{
						break;
					}
					var propertyName = ReadString();
					element.Add(propertyName, ReadElement(propertyType));
				}
				return element;
			}
			case TypeId.IntList:
			{
				var count = _binaryReader.ReadInt32();
				var array = new int[count];
				for (int i = 0; i < count; i++)
				{
					array[i] = _binaryReader.ReadInt32();
				}
				return array;
			}
			case TypeId.LongList:
			{
				var count = _binaryReader.ReadInt32();
				var array = new long[count];
				for (int i = 0; i < count; i++)
				{
					array[i] = _binaryReader.ReadInt64();
				}
				return array;
			}
			default:
				break;
		}
		throw new ArgumentOutOfRangeException($"Unknown type {typeId}");
	}

	private void Write(BinaryWriter binaryWriter, object element)
	{
		switch (element)
		{
			case byte b:
				binaryWriter.Write(b);
				break;
			case short s:
				binaryWriter.Write(s);
				break;
			case int i:
				binaryWriter.Write(i);
				break;
			case long l:
				binaryWriter.Write(l);
				break;
			case float f:
				binaryWriter.Write(f);
				break;
			case double d:
				binaryWriter.Write(d);
				break;
			case string str:
				// Write length as short, then bytes
				var maxBytesCount = _noBomEncoding.GetMaxByteCount(str.Length);
				if (maxBytesCount > short.MaxValue)
				{
					throw new ArgumentOutOfRangeException("String is too long to write");
				}
				Span<byte> buffer = stackalloc byte[maxBytesCount]; // 64k max is safe on stack
				var actualCount = _noBomEncoding.GetBytes(str, buffer);
				buffer = buffer[..actualCount];
				binaryWriter.Write(checked((short)actualCount));
				binaryWriter.Write(buffer);
				break;
			case CompoundNbtElement compound:
			{
				if (ReferenceEquals(compound, RootElement))
				{
					// Write root name only for root compound! (That's pretty bad design IMHO, why it should be different... Especially considering that it is not really used)
					Write(binaryWriter, RootName);
				}
				foreach (var kvp in compound)
				{
					binaryWriter.Write((byte)GetValueTypeId(kvp.Value));
					Write(binaryWriter, kvp.Key);
					Write(binaryWriter, kvp.Value);
				}
				// End of compound
				binaryWriter.Write((byte)TypeId.Unknown);
				break;
			}
			case ArrayList list:
			{
				if (list.Count == 0)
				{
					// Write empty list with Unknown type
					throw new Exception("Can not save empty ArrayList because element type is not known, use List<T> in this case"); // So I should no longer promote ArrayList on deserialization and create proper list instead!
				}
				var elementType = GetValueTypeId(list[0] ?? throw new Exception("Can not store null"));
				binaryWriter.Write((byte)elementType);
				binaryWriter.Write(list.Count);
				foreach (var item in list)
				{
					Write(binaryWriter, item);
				}
				break;
			}
			case byte[] list:
			{
				binaryWriter.Write(list.Length);
				binaryWriter.Write(list);
				break;
			}
			case int[] list:
			{
				binaryWriter.Write(list.Length);
				for (int i = 0, m = list.Length; i < m; i++)
				{
					binaryWriter.Write(list[i]);
				}
				break;
			}
			case long[] list:
			{
				binaryWriter.Write(list.Length);
				for (int i = 0, m = list.Length; i < m; i++)
				{
					binaryWriter.Write(list[i]);
				}
				break;
			}
			case var genericList when genericList?.GetType().IsGenericType == true && genericList.GetType().GetGenericTypeDefinition() == typeof(List<>):
			{
				var list = (IList)genericList;
				var elementType = GetTypeId(genericList.GetType().GetGenericArguments()[0]);
				binaryWriter.Write((byte)elementType);
				binaryWriter.Write(list.Count);
				foreach (var item in list)
				{
					Write(binaryWriter, item);
				}
				break;
			}
			default:
				throw new ArgumentOutOfRangeException($"Unknown type for writing: {element?.GetType()}");
		}
	}

	TypeId GetValueTypeId(object value)
	{
		return value switch
		{
			byte => TypeId.Byte,
			short => TypeId.Short,
			int => TypeId.Int,
			long => TypeId.Long,
			float => TypeId.Float,
			double => TypeId.Double,
			string => TypeId.String,
			ArrayList => TypeId.List,
			byte[] => TypeId.ByteList,
			int[] => TypeId.IntList,
			long[] => TypeId.LongList,
			CompoundNbtElement => TypeId.Compound,
			null => throw new ArgumentOutOfRangeException($"Null Value"),
			var list when list?.GetType().IsGenericType == true && list.GetType().GetGenericTypeDefinition() == typeof(List<>) => TypeId.List, // last resort because it is more expensive
			_ => throw new ArgumentOutOfRangeException($"Unknown type for writing: {value?.GetType().Name}"),
		};
	}

	TypeId GetTypeId(Type type)
	{
		if (type == typeof(byte)) return TypeId.Byte;
		if (type == typeof(short)) return TypeId.Short;
		if (type == typeof(int)) return TypeId.Int;
		if (type == typeof(long)) return TypeId.Long;
		if (type == typeof(float)) return TypeId.Float;
		if (type == typeof(double)) return TypeId.Double;
		if (type == typeof(string)) return TypeId.String;
		if (type == typeof(ArrayList)) return TypeId.List;
		if (type == typeof(byte[])) return TypeId.ByteList;
		if (type == typeof(int[])) return TypeId.IntList;
		if (type == typeof(long[])) return TypeId.LongList;
		if (type == typeof(CompoundNbtElement)) return TypeId.Compound;
		if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>)) return TypeId.List;
		throw new ArgumentOutOfRangeException($"Unknown type for writing: {type.Name}");
	}

	Type GetTypeFromTypeId(TypeId typeId)
	{
		return typeId switch
		{
			TypeId.Byte => typeof(byte),
			TypeId.Short => typeof(short),
			TypeId.Int => typeof(int),
			TypeId.Long => typeof(long),
			TypeId.Float => typeof(float),
			TypeId.Double => typeof(double),
			TypeId.String => typeof(string),
			TypeId.List => typeof(List<>),
			TypeId.ByteList => typeof(byte[]),
			TypeId.IntList => typeof(int[]),
			TypeId.LongList => typeof(long[]),
			TypeId.Compound => typeof(CompoundNbtElement),
			_ => throw new ArgumentOutOfRangeException($"Unknown TypeId: {typeId}")
		};
	}

	public void WriteTo(BinaryWriter binaryWriter)
	{
		// same header that was read (if any!)
		var originalPosition = binaryWriter.BaseStream.Position;
		binaryWriter.Write(Version);
		binaryWriter.Write(Size); // Need to update that after writing! That's also pretty bad design choice IMHO, it is excessive data.
		binaryWriter.Write((byte)GetValueTypeId(RootElement));
		Write(binaryWriter, RootElement);

		if (binaryWriter.BaseStream.CanSeek)
		{
#if DEBUG
			var before = binaryWriter.BaseStream.Position;
			binaryWriter.Flush();
			var after = binaryWriter.BaseStream.Position;
			if (before != after)
			{
				throw new Exception("Stream position changed after flush! Not expected from binaryWriter. If that happens, the logic needs to be reviewed.");
			}
#endif

			// truncate if needed (when rewriting existing file with less data)
			binaryWriter.BaseStream.SetLength(binaryWriter.BaseStream.Position);

			// Update size in header
			var endPosition = binaryWriter.BaseStream.Position;
			binaryWriter.BaseStream.Position = originalPosition + 4; // after version
			binaryWriter.Write((int)(endPosition - originalPosition - 8));
			binaryWriter.BaseStream.Position = endPosition;
		}
		Size = (int)(binaryWriter.BaseStream.Position - originalPosition - 8);

		binaryWriter.Flush();
	}

	public void WriteTo(Stream stream)
	{
		WriteTo(new BinaryWriter(stream));
	}
}

public abstract class NbtElement
{
	private protected NbtElement(TypeId typeId)
	{
		TypeId = typeId;
	}
	private TypeId TypeId { get; }
}

/*
public class PrimitiveNbtElement : NbtElement
{
	public object Value { get; }

	public PrimitiveNbtElement(TypeId typeId, object value)
		: base(typeId)
	{
		Value = value;
	}
}
*/

public sealed class CompoundNbtElement : NbtElement, IDictionary<string, object>
{
	private IDictionary<string, object> _children = new Dictionary<string, object>();
	private List<string> _keysOrder = new List<string>();

	public CompoundNbtElement()
		: base(TypeId.Compound)
	{
	}

	public object this[string key]
	{
		get => _children[key];
		set
		{
			var existing = _children.ContainsKey(key);
			_children[key] = value;
			if (!existing && _children.ContainsKey(key)) // now it does
			{
				_keysOrder.Add(key);
			}
		}
	}

	public ICollection<string> Keys => _children.Keys;

	public ICollection<object> Values => _children.Values;

	public int Count => _children.Count;

	public bool IsReadOnly => _children.IsReadOnly;

	public void Add(string key, object value)
	{
		_children.Add(key, value);
		_keysOrder.Add(key);
	}

	public void Add(KeyValuePair<string, object> item)
	{
		_children.Add(item);
		_keysOrder.Add(item.Key);
	}

	public void Clear()
	{
		_children.Clear();
		_keysOrder.Clear();
	}

	public bool Contains(KeyValuePair<string, object> item)
	{
		return _children.Contains(item);
	}

	public bool ContainsKey(string key)
	{
		return _children.ContainsKey(key);
	}

	public void CopyTo(KeyValuePair<string, object>[] array, int arrayIndex)
	{
		_children.CopyTo(array, arrayIndex);
	}

	public bool Remove(string key)
	{
		var ok = _children.Remove(key);
		if (ok)
		{
			_keysOrder.Remove(key);
		}
		return ok;
	}

	public bool Remove(KeyValuePair<string, object> item)
	{
		_keysOrder.Remove(item.Key);
		return _children.Remove(item);
	}

	public bool TryGetValue(string key, [MaybeNullWhen(false)] out object value)
	{
		return _children.TryGetValue(key, out value);
	}

	public IEnumerator<KeyValuePair<string, object>> GetEnumerator()
	{
		return new Enumerator(this, _keysOrder.GetEnumerator());
	}

	IEnumerator IEnumerable.GetEnumerator()
	{
		return GetEnumerator();
	}

	private class Enumerator : IEnumerator<KeyValuePair<string, object>>
	{
		private readonly CompoundNbtElement _compound;
		private readonly IEnumerator<string> _orderedKeysEnumerator;

		public Enumerator(CompoundNbtElement compound, IEnumerator<string> orderedKeysEnumerator)
		{
			_compound = compound;
			_orderedKeysEnumerator = orderedKeysEnumerator;
		}

		public KeyValuePair<string, object> Current => new KeyValuePair<string, object>(_orderedKeysEnumerator.Current, _compound._children[_orderedKeysEnumerator.Current]);

		object IEnumerator.Current => Current;

		public void Dispose()
		{
			_orderedKeysEnumerator.Dispose();
		}

		public bool MoveNext()
		{
			return _orderedKeysEnumerator.MoveNext();
		}

		public void Reset()
		{
			_orderedKeysEnumerator.Reset();
		}
	}
}
