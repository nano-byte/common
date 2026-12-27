// Copyright Bastian Eicher
// Licensed under the MIT License

using NanoByte.Common.Storage;

namespace NanoByte.Common.Collections;

/// <summary>
/// Contains test methods for <see cref="XmlDictionary"/>.
/// </summary>
public class XmlDictionaryTest
{
    [Fact]
    public void TestSaveLoad()
    {
        var dictionary1 = new XmlDictionary
        {
            {"key1", "value1"},
            {"key2", "value2"}
        };

        // Serialize and deserialize data
        string data = dictionary1.ToXmlString();
        var dictionary2 = XmlStorage.FromXmlString<XmlDictionary>(data);

        // Ensure data stayed the same
        dictionary2.Should().Equal(dictionary1, because: "Serialized objects should be equal.");
        ReferenceEquals(dictionary1, dictionary2).Should().BeFalse(because: "Serialized objects should not return the same reference.");
    }

    [Fact]
    public void TestContainsKey()
    {
        var dictionary = new XmlDictionary
        {
            {"key1", "value1"}
        };
        dictionary.ContainsKey("key1").Should().BeTrue();
        dictionary.ContainsKey("key2").Should().BeFalse();
    }

    [Fact]
    public void TestContainsValue()
    {
        var dictionary = new XmlDictionary
        {
            {"key1", "value1"}
        };
        dictionary.ContainsValue("value1").Should().BeTrue();
        dictionary.ContainsValue("value2").Should().BeFalse();
    }

    [Fact]
    public void TestGetValue()
    {
        var dictionary = new XmlDictionary
        {
            {"key1", "value1"},
            {"key2", "value2"}
        };
        dictionary.GetValue("key1").Should().Be("value1");
    }

    [Fact]
    public void ShouldRejectDuplicateKeys()
    {
        var dictionary = new XmlDictionary
        {
            {"key1", "value1"},
            {"key2", "value2"}
        };

        // Check for duplicate keys when adding new entries
        dictionary.Invoking(x => x.Add("key1", "newValue1")).Should().Throw<ArgumentException>();

        // Check for duplicate keys when modifying existing entries
        var entry = new XmlDictionaryEntry("key3", "value3");
        dictionary.Add(entry);
        entry.Invoking(x => x.Key = "key1").Should().Throw<InvalidOperationException>();
        entry.Key.Should().Be("key3");
    }

    [Fact]
    public void ShouldAllowSettingSameKey()
    {
        var entry = new XmlDictionaryEntry("key1", "value1");
        var dictionary = new XmlDictionary {entry};

        entry.Key = "key1";
        dictionary.GetValue("key1").Should().Be("value1");
    }

    [Fact]
    public void ShouldNotCheckKeysOfDetachedEntries()
    {
        XmlDictionaryEntry removed = new("a", "1"), replaced = new("b", "2"), cleared = new("c", "3");
        var dictionary = new XmlDictionary {removed, replaced, cleared, {"other", "4"}};

        dictionary.Remove("a");
        removed.Key = "other";

        dictionary[0] = new("d", "5");
        replaced.Key = "other";

        dictionary.Clear();
        dictionary.Add("other", "4");
        cleared.Key = "other";
    }

    /// <summary>
    /// Makes sure removing an entry from one dictionary does not disable the duplicate detection of another one it was added to later.
    /// </summary>
    [Fact]
    public void ShouldKeepCheckingKeysOfMovedEntries()
    {
        var entry = new XmlDictionaryEntry("a", "1");
        var oldDictionary = new XmlDictionary {entry};
        _ = new XmlDictionary {{"b", "2"}, entry};

        oldDictionary.Clear();

        entry.Invoking(x => x.Key = "b").Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void ShouldRejectDuplicateKeysWhenReplacing()
    {
        var dictionary = new XmlDictionary {{"a", "1"}, {"b", "2"}};

        dictionary.Invoking(x => x[0] = new("b", "3")).Should().Throw<ArgumentException>();
        dictionary.ToDictionary().Should().Equal(new Dictionary<string, string> {["a"] = "1", ["b"] = "2"});
    }

    [Fact]
    public void ShouldCheckKeysOfReplacingEntries()
    {
        var dictionary = new XmlDictionary {{"a", "1"}, {"b", "2"}};

        var sameKey = new XmlDictionaryEntry("a", "3");
        dictionary[0] = sameKey;
        dictionary[0] = sameKey; // Replacing an entry with itself must not detach it
        dictionary.GetValue("a").Should().Be("3");

        sameKey.Invoking(x => x.Key = "b").Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void ShouldAllowMultipleEmptyKeys()
    {
        var dictionary = new XmlDictionary {{"", "1"}, {"", "2"}, {"a", "3"}};
        dictionary[2] = new("", "4");
        dictionary[0].Key = "";

        XmlStorage.FromXmlString<XmlDictionary>(dictionary.ToXmlString()).Should().Equal(dictionary);
    }
}