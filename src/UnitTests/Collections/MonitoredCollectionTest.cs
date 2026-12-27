// Copyright Bastian Eicher
// Licensed under the MIT License

namespace NanoByte.Common.Collections;

/// <summary>
/// Contains test methods for <see cref="MonitoredCollection{T}"/>.
/// </summary>
public class MonitoredCollectionTest
{
    [Fact]
    public void AddRaisesEvents()
    {
        var collection = new MonitoredCollection<string>();
        int changedCount = 0;
        int addedCount = 0;
        string? addedItem = null;

        collection.Changed += () => changedCount++;
        collection.Added += item =>
        {
            addedCount++;
            addedItem = item;
        };

        collection.Add("test");

        changedCount.Should().Be(1);
        addedCount.Should().Be(1);
        addedItem.Should().Be("test");
    }

    [Fact]
    public void RemoveRaisesEvents()
    {
        var collection = new MonitoredCollection<string> {"test"};
        int changedCount = 0;
        int removingCount = 0;
        int removedCount = 0;
        string? removingItem = null;
        string? removedItem = null;

        collection.Changed += () => changedCount++;
        collection.Removing += item =>
        {
            removingCount++;
            removingItem = item;
        };
        collection.Removed += item =>
        {
            removedCount++;
            removedItem = item;
        };

        collection.Remove("test");

        changedCount.Should().Be(1);
        removingCount.Should().Be(1);
        removingItem.Should().Be("test");
        removedCount.Should().Be(1);
        removedItem.Should().Be("test");
    }

    [Fact]
    public void ClearRaisesEvents()
    {
        var collection = new MonitoredCollection<string> {"item1", "item2"};
        int changedCount = 0;
        int removedCount = 0;

        collection.Changed += () => changedCount++;
        collection.Removed += _ => removedCount++;

        collection.Clear();

        changedCount.Should().Be(1);
        removedCount.Should().Be(2);
    }

    [Fact]
    public void InsertRaisesEvents()
    {
        var collection = new MonitoredCollection<string>();
        int changedCount = 0;
        int addedCount = 0;

        collection.Changed += () => changedCount++;
        collection.Added += _ => addedCount++;

        collection.Insert(0, "test");

        changedCount.Should().Be(1);
        addedCount.Should().Be(1);
    }

    [Fact]
    public void SetItemRaisesEvents()
    {
        var collection = new MonitoredCollection<string> {"old"};
        int changedCount = 0;
        int removedCount = 0;
        int addedCount = 0;

        collection.Changed += () => changedCount++;
        collection.Removed += _ => removedCount++;
        collection.Added += _ => addedCount++;

        collection[0] = "new";

        changedCount.Should().Be(1);
        removedCount.Should().Be(1);
        addedCount.Should().Be(1);
    }

    [Fact]
    public void MaxElementsLimitEnforced()
    {
        var collection = new MonitoredCollection<string>(maxElements: 2);
        collection.Add("item1");
        collection.Add("item2");

        collection.Invoking(c => c.Add("item3"))
                  .Should().Throw<InvalidOperationException>();
    }

    private static List<string> RecordEvents(MonitoredCollection<string> collection)
    {
        var events = new List<string>();
        collection.Added += item => events.Add($"Added {item}");
        collection.Removed += item => events.Add($"Removed {item}");
        collection.Changed += () => events.Add("Changed");
        return events;
    }

    [Fact]
    public void AddManyRaisesEventsEnBloc()
    {
        var collection = new MonitoredCollection<string> {"a"};
        var events = RecordEvents(collection);

        collection.AddMany(["a", "b", "c"]);

        collection.Should().Equal("a", "b", "c");
        events.Should().Equal("Added b", "Added c", "Changed");
    }

    [Fact]
    public void SetManyRaisesEventsEnBloc()
    {
        var collection = new MonitoredCollection<string> {"a", "b"};
        var events = RecordEvents(collection);

        collection.SetMany(["b", "c"]);

        collection.Should().Equal("b", "c");
        events.Should().Equal("Removed a", "Added c", "Changed");
    }

    /// <summary>
    /// Makes sure events are raised for the items added before an exception occurred and also for any later changes.
    /// </summary>
    [Fact]
    public void AddManyRaisesEventsAfterException()
    {
        var collection = new MonitoredCollection<string>(maxElements: 2);
        var events = RecordEvents(collection);

        collection.Invoking(c => c.AddMany(["a", "b", "c"]))
                  .Should().Throw<InvalidOperationException>();
        collection.Should().Equal("a", "b");
        events.Should().Equal("Added a", "Added b", "Changed");

        events.Clear();
        collection.Remove("a");
        events.Should().Equal("Removed a", "Changed");
    }

    /// <summary>
    /// Makes sure events are raised for the items removed before an exception occurred and also for any later changes.
    /// </summary>
    [Fact]
    public void SetManyRaisesEventsAfterExceptionWhileRemoving()
    {
        var collection = new MonitoredCollection<string> {"a", "b", "c"};
        var events = RecordEvents(collection);
        collection.Removing += item =>
        {
            if (item == "b") throw new InvalidOperationException("Test");
        };

        collection.Invoking(c => c.SetMany(["d"]))
                  .Should().Throw<InvalidOperationException>().WithMessage("Test");
        collection.Should().Equal("b", "c");
        events.Should().Equal("Removed a", "Changed");

        events.Clear();
        collection.Add("e");
        events.Should().Equal("Added e", "Changed");
    }

    [Fact]
    public void SetManyRaisesEventsAfterExceptionWhileAdding()
    {
        var collection = new MonitoredCollection<string>(maxElements: 2) {"a", "b"};
        var events = RecordEvents(collection);

        collection.Invoking(c => c.SetMany(["b", "c", "d"]))
                  .Should().Throw<InvalidOperationException>();
        collection.Should().Equal("b", "c");
        events.Should().Equal("Removed a", "Added c", "Changed");
    }
}
