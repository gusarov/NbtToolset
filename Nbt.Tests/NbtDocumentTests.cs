using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Collections;
using System.Collections.Generic;
using System.Text.Json;

namespace Nbt.Tests;

[TestClass]
[DoNotParallelize]
public sealed class NbtDocumentTests
{
	[TestInitialize]
	public void Initialize()
	{
	}

	[TestCleanup]
	public void Cleanup()
	{
	}

	[TestMethod]
	public void Should_read_header()
	{
		using var file = File.OpenRead("level.dat");
		var sut = new NbtDocument(file);
		// check 2 header integers
		Assert.AreEqual(10, sut.Version);
		Assert.AreEqual(file.Length - 8, sut.Size); // 8 bytes header
	}

	[TestMethod]
	public void Should_read_get_root_element_type()
	{
		using var file = File.OpenRead("level.dat");
		var sut = new NbtDocument(file);
		Assert.IsInstanceOfType<CompoundNbtElement>(sut.RootElement);
		var root = (CompoundNbtElement)sut.RootElement;
		Assert.AreEqual(113, root.Count);
		Assert.AreEqual("BiomeOverride", root.Keys.First());
		Assert.IsTrue(root.ContainsKey("LevelName"));
		Assert.AreEqual("Bedrock level", root["LevelName"]);
		Console.WriteLine(root);
	}

	[TestMethod]
	public void Should_write_it_back_same_as_it_was()
	{
		using var file = File.OpenRead("level.dat");
		var sut = new NbtDocument(file);

		using (var fileWrite = File.Open("level_write.dat", FileMode.Create, FileAccess.Write, FileShare.Read))
		{
			sut.WriteTo(fileWrite);
		}

		var expected = File.ReadAllBytes("level.dat");
		var actual = File.ReadAllBytes("level_write.dat");

		// skip headers
		for (int i = 8; i < expected.Length; i++)
		{
			Assert.AreEqual(expected[i], actual[i], $"Position {i} (0x{i:X2})");
		}

		// Full comparison
		Assert.AreEqual(expected.Length, actual.Length);
		for (int i = 0; i < expected.Length; i++)
		{
			Assert.AreEqual(expected[i], actual[i], $"Position {i} (0x{i:X2})");
		}
	}

	[TestMethod]
	public void Should_write_it_back_updated()
	{
		using var file = File.OpenRead("level.dat");
		var sut = new NbtDocument(file);

		((CompoundNbtElement)sut.RootElement)["Difficulty"] = 777;

		using (var fileWrite = File.OpenWrite("level_updated.dat"))
		{
			sut.WriteTo(fileWrite);
		}

		using var file2 = File.OpenRead("level_updated.dat");
		var sut2 = new NbtDocument(file2);

		Assert.AreEqual(777, ((CompoundNbtElement)sut2.RootElement)["Difficulty"]);
	}

	[TestMethod]
	public void Should_write_it_back_level_renamed_to_new_size()
	{
		using var file = File.OpenRead("level.dat");
		var sut = new NbtDocument(file);

		var root = (CompoundNbtElement)sut.RootElement;
		var original = root["LevelName"];
		root["LevelName"] = original + " New"; // +4 byte

		using (var fileWrite = File.OpenWrite("level_updated.dat"))
		{
			sut.WriteTo(fileWrite);
		}

		using var file2 = File.OpenRead("level_updated.dat");
		var sut2 = new NbtDocument(file2);

		Assert.AreEqual(original + " New", ((CompoundNbtElement)sut2.RootElement)["LevelName"]);
		Assert.AreEqual(file2.Length, file.Length + 4); // +4 byte
		Assert.AreEqual(file2.Length - 8, sut2.Size);
		Assert.AreEqual(file2.Length - 8, sut.Size); // original also updates after it was written
	}

	[TestMethod]
	public void Should_support_creating_new_docs()
	{
		var sut = new NbtDocument();
		sut.RootCompound["key1"] = "value1";

		using (var fileWrite = File.OpenWrite("created.dat"))
		{
			sut.WriteTo(fileWrite);
		}

		using var file2 = File.OpenRead("created.dat");
		var sut2 = new NbtDocument(file2);

		Assert.AreEqual("value1", sut2.RootCompound["key1"]);
	}

	[TestMethod]
	public void Should_support_byte_arrays()
	{
		var sut = new NbtDocument();
		sut.RootCompound["key1"] = new byte[] { 1, 2, 3 };

		using (var fileWrite = File.OpenWrite("created.dat"))
		{
			sut.WriteTo(fileWrite);
		}

		using var file2 = File.OpenRead("created.dat");
		var sut2 = new NbtDocument(file2);

		CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, (byte[])sut2.RootCompound["key1"]);
	}

	[TestMethod]
	public void Should_support_int_arrays()
	{
		var sut = new NbtDocument();
		sut.RootCompound["key1"] = new int[] { 1, 2, int.MaxValue };

		using (var fileWrite = File.OpenWrite("created.dat"))
		{
			sut.WriteTo(fileWrite);
		}

		using var file2 = File.OpenRead("created.dat");
		var sut2 = new NbtDocument(file2);

		CollectionAssert.AreEqual(new int[] { 1, 2, int.MaxValue }, (int[])sut2.RootCompound["key1"]);
	}

	[TestMethod]
	public void Should_support_long_arrays()
	{
		var sut = new NbtDocument();
		sut.RootCompound["key1"] = new long[] { 1, 2, long.MaxValue };

		using (var fileWrite = File.OpenWrite("created.dat"))
		{
			sut.WriteTo(fileWrite);
		}

		using var file2 = File.OpenRead("created.dat");
		var sut2 = new NbtDocument(file2);

		CollectionAssert.AreEqual(new long[] { 1, 2, long.MaxValue }, (long[])sut2.RootCompound["key1"]);
	}

	[TestMethod]
	public void Should_support_list_of_strings()
	{
		var sut = new NbtDocument();
		sut.RootCompound["key1"] = new ArrayList { "value1", "value2", "value3" };

		using (var fileWrite = File.OpenWrite("created.dat"))
		{
			sut.WriteTo(fileWrite);
		}

		using var file2 = File.OpenRead("created.dat");
		var sut2 = new NbtDocument(file2);

		CollectionAssert.AreEqual(new ArrayList { "value1", "value2", "value3" }, (List<string>)sut2.RootCompound["key1"]);
	}

	[TestMethod]
	public void Should_support_generic_list_of_strings()
	{
		var sut = new NbtDocument();
		sut.RootCompound["key1"] = new List<string> { "value1", "value2", "value3" };

		using (var fileWrite = File.OpenWrite("created.dat"))
		{
			sut.WriteTo(fileWrite);
		}

		using var file2 = File.OpenRead("created.dat");
		var sut2 = new NbtDocument(file2);

		CollectionAssert.AreEqual(new List<string> { "value1", "value2", "value3" }, (List<string>)sut2.RootCompound["key1"]);
	}

	[TestMethod]
	public void Should_support_generic_list_of_byte()
	{
		var sut = new NbtDocument();
		sut.RootCompound["key1"] = new List<byte> { 1, 2, 3 };

		using (var fileWrite = File.OpenWrite("created.dat"))
		{
			sut.WriteTo(fileWrite);
		}

		using var file2 = File.OpenRead("created.dat");
		var sut2 = new NbtDocument(file2);

		CollectionAssert.AreEqual(new List<byte> { 1, 2, 3 }, (List<byte>)sut2.RootCompound["key1"]);
	}

	[TestMethod]
	public void Should_support_generic_list_of_short()
	{
		var sut = new NbtDocument();
		sut.RootCompound["key1"] = new List<short> { 1, 2, short.MaxValue };

		using (var fileWrite = File.OpenWrite("created.dat"))
		{
			sut.WriteTo(fileWrite);
		}

		using var file2 = File.OpenRead("created.dat");
		var sut2 = new NbtDocument(file2);

		CollectionAssert.AreEqual(new List<short> { 1, 2, short.MaxValue }, (List<short>)sut2.RootCompound["key1"]);
	}

	[TestMethod]
	public void Should_support_generic_list_of_int()
	{
		var sut = new NbtDocument();
		sut.RootCompound["key1"] = new List<int> { 1, 2, int.MaxValue };

		using (var fileWrite = File.OpenWrite("created.dat"))
		{
			sut.WriteTo(fileWrite);
		}

		using var file2 = File.OpenRead("created.dat");
		var sut2 = new NbtDocument(file2);

		CollectionAssert.AreEqual(new List<int> { 1, 2, int.MaxValue }, (List<int>)sut2.RootCompound["key1"]);
	}

	[TestMethod]
	public void Should_support_generic_list_of_long()
	{
		var sut = new NbtDocument();
		sut.RootCompound["key1"] = new List<long> { 1, 2, long.MaxValue };

		using (var fileWrite = File.OpenWrite("created.dat"))
		{
			sut.WriteTo(fileWrite);
		}

		using var file2 = File.OpenRead("created.dat");
		var sut2 = new NbtDocument(file2);

		CollectionAssert.AreEqual(new List<long> { 1, 2, long.MaxValue }, (List<long>)sut2.RootCompound["key1"]);
	}

	[TestMethod]
	public void Should_support_generic_list_of_float()
	{
		var sut = new NbtDocument();
		sut.RootCompound["key1"] = new List<float> { 1, 2, 3.5f };

		using (var fileWrite = File.OpenWrite("created.dat"))
		{
			sut.WriteTo(fileWrite);
		}

		using var file2 = File.OpenRead("created.dat");
		var sut2 = new NbtDocument(file2);

		CollectionAssert.AreEqual(new List<float> { 1, 2, 3.5f }, (List<float>)sut2.RootCompound["key1"]);
	}

	[TestMethod]
	public void Should_support_generic_list_of_double()
	{
		var sut = new NbtDocument();
		sut.RootCompound["key1"] = new List<double> { 1, 2, 3.5 };

		using (var fileWrite = File.OpenWrite("created.dat"))
		{
			sut.WriteTo(fileWrite);
		}

		using var file2 = File.OpenRead("created.dat");
		var sut2 = new NbtDocument(file2);

		CollectionAssert.AreEqual(new List<double> { 1, 2, 3.5 }, (List<double>)sut2.RootCompound["key1"]);
	}

	[TestMethod]
	public void Should_support_list_of_list()
	{
		var sut = new NbtDocument();
		sut.RootCompound["key1"] = new ArrayList { new List<string> { "asd", "def" } };

		using (var fileWrite = File.OpenWrite("created.dat"))
		{
			sut.WriteTo(fileWrite);
		}

		using var file2 = File.OpenRead("created.dat");
		var sut2 = new NbtDocument(file2);

		var inner = (List<string>)((ArrayList)sut2.RootCompound["key1"])[0];

		CollectionAssert.AreEqual(new List<string> { "asd", "def" } , inner);
	}

	[TestMethod]
	public void Should_support_generic_list_of_compounds()
	{
		var sut = new NbtDocument();
		sut.RootCompound["key1"] = new List<CompoundNbtElement> { new CompoundNbtElement{
			["subkey1"] = "value1",
		} };

		using (var fileWrite = File.OpenWrite("created.dat"))
		{
			sut.WriteTo(fileWrite);
		}

		using var file2 = File.OpenRead("created.dat");
		var sut2 = new NbtDocument(file2);

		var test = (List<CompoundNbtElement>)sut2.RootCompound["key1"];
		Assert.AreEqual("value1", test[0]["subkey1"]);
	}

	[TestMethod]
	public void Should_support_generic_list_of_arrays()
	{
		var sut = new NbtDocument();
		sut.RootCompound["key1"] = new List<long[]> { new long[] { 44L } };

		using (var fileWrite = File.OpenWrite("created.dat"))
		{
			sut.WriteTo(fileWrite);
		}

		using var file2 = File.OpenRead("created.dat");
		var sut2 = new NbtDocument(file2);

		CollectionAssert.AreEqual(new List<long[]> { new long[] { 44L } }, (List<long[]>)sut2.RootCompound["key1"]);
	}
}
