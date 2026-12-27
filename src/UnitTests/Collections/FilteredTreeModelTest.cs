// Copyright Bastian Eicher
// Licensed under the MIT License

namespace NanoByte.Common.Collections;

/// <summary>
/// Contains test methods for <see cref="FilteredTreeModel{T}"/>.
/// </summary>
public class FilteredTreeModelTest
{
    private class TestElement(string name) : INamed
    {
        public string Name { get; set; } = name;
    }

    private static FilteredTreeModel<TestElement> CreateModel(params string[] names)
        => new() {Entries = new(names.Select(x => new TestElement(x)))};

    private static IEnumerable<FilteredTreeNode<TestElement>> Flatten(IEnumerable<FilteredTreeNode<TestElement>> nodes)
        => nodes.SelectMany(x => new[] {x}.Concat(Flatten(x.Children)));

    [Fact]
    public void BuildsHierarchyFromSeparator()
    {
        var model = CreateModel("a|x", "a|y", "b");

        var roots = model.Build();

        roots.Select(x => x.Key).Should().Equal("a", "b");
        roots[0].IsEntry.Should().BeFalse();
        roots[0].Children.Select(x => x.Text).Should().Equal("x", "y");
        roots[0].Children[0].Key.Should().Be("a|x");
        roots[0].Children[0].Parent.Should().BeSameAs(roots[0]);
        roots[0].Children[0].Entry.Should().BeSameAs(model.Entries!["a|x"]);
        roots[1].IsEntry.Should().BeTrue();
    }

    [Fact]
    public void ReusesEntryNodeAsParent()
    {
        var model = CreateModel("a", "a|x");

        var roots = model.Build();

        roots.Should().ContainSingle();
        roots[0].IsEntry.Should().BeTrue();
        roots[0].Children.Should().ContainSingle().Which.Key.Should().Be("a|x");
    }

    [Fact]
    public void UsesCustomSeparator()
    {
        var model = CreateModel("a/x");
        model.Separator = '/';

        model.Build().Should().ContainSingle().Which.Children.Should().ContainSingle().Which.Text.Should().Be("x");
    }

    [Fact]
    public void FilterHidesNonMatchingEntries()
    {
        var model = CreateModel("a|match", "a|other", "b");
        model.Filter = "MATCH";

        Flatten(model.Build()).Where(x => x.IsEntry).Select(x => x.Key).Should().Equal("a|match");
    }

    [Fact]
    public void FilterKeepsSelectedAndCheckedEntries()
    {
        var model = CreateModel("checked", "match", "other", "selected");
        model.CheckedEntries.Add(model.Entries!["checked"]);
        model.SelectedEntry = model.Entries["selected"];
        model.Filter = "match";

        model.Build().Select(x => x.Key).Should().Equal("checked", "match", "selected");
    }

    [Fact]
    public void FilterExpandsAncestorsOfMatches()
    {
        var model = CreateModel("a|b|match", "a|c|other", "d|e");
        model.CheckedEntries.Add(model.Entries!["a|c|other"]);
        model.Filter = "match";

        Flatten(model.Build()).Where(x => x.Expanded).Select(x => x.Key)
                              .Should().BeEquivalentTo("a", "a|b", "a|c", "a|b|match");
    }

    [Fact]
    public void FilterExpandsParentsWithFullNameMatch()
    {
        var model = CreateModel("group|sub|x");
        model.Filter = "group";

        var nodes = Flatten(model.Build()).ToDictionary(x => x.Key);

        nodes["group"].Expanded.Should().BeTrue();
        nodes["group|sub"].Expanded.Should().BeFalse("expansion does not go beyond the first level below the match");
    }

    [Fact]
    public void RestoresExpandedKeysCaseInsensitive()
    {
        var model = CreateModel("a|x", "b|y");

        var roots = model.Build(expandedKeys: ["A"]);

        roots[0].Expanded.Should().BeTrue();
        roots[1].Expanded.Should().BeFalse();
    }

    [Fact]
    public void ChecksFullyCheckedParents()
    {
        var model = CreateModel("a|x", "a|y", "b|x", "b|y");
        model.CheckedEntries.Add(model.Entries!["a|x"]);
        model.CheckedEntries.Add(model.Entries["a|y"]);
        model.CheckedEntries.Add(model.Entries["b|x"]);

        var roots = model.Build();

        roots[0].Checked.Should().BeTrue();
        roots[1].Checked.Should().BeFalse();
    }

    [Fact]
    public void SetCheckedAppliesToDescendants()
    {
        var model = CreateModel("a|x", "a|y", "b");
        var roots = model.Build();

        model.SetChecked(roots[0], true);
        roots[0].Children.Should().OnlyContain(x => x.Checked);
        model.CheckedEntries.Select(x => x.Name).Should().BeEquivalentTo("a|x", "a|y");

        model.SetChecked(roots[0].Children[0], false);
        model.CheckedEntries.Select(x => x.Name).Should().BeEquivalentTo("a|y");
    }

    [Fact]
    public void SelectedEntryResolvesClones()
    {
        var model = CreateModel("a|x");
        model.SelectedEntry = new TestElement("a|x");

        model.Build();

        model.SelectedEntry.Should().BeSameAs(model.Entries!["a|x"]);
        model.SelectedNode!.Key.Should().Be("a|x");
    }

    [Fact]
    public void SelectIntermediateNodeClearsSelectedEntry()
    {
        var model = CreateModel("a|x");
        var roots = model.Build();

        model.Select(roots[0].Children[0]);
        model.SelectedEntry.Should().BeSameAs(model.Entries!["a|x"]);

        model.Select(roots[0]);
        model.SelectedEntry.Should().BeNull();
        model.SelectedNode.Should().BeSameAs(roots[0]);
    }

    [Fact]
    public void FindsNodesByKey()
    {
        var model = CreateModel("a|x");
        model.Build();

        model.Find("A|X")!.Key.Should().Be("a|x");
        model.Find("missing").Should().BeNull();
    }

    [Fact]
    public void RaisesChanged()
    {
        var model = CreateModel("a");
        int count = 0;
        model.Changed += () => count++;

        model.Entries!.Add(new("b"));
        count.Should().Be(1);

        model.Filter = "x";
        model.Filter = "x";
        count.Should().Be(2, "setting the same filter again is not a change");

        model.Separator = '/';
        count.Should().Be(3);
    }

    [Fact]
    public void SettingEntriesClearsCheckedEntriesAndUnsubscribes()
    {
        var model = CreateModel("a");
        var oldEntries = model.Entries!;
        model.CheckedEntries.Add(oldEntries["a"]);
        int count = 0;
        model.Changed += () => count++;

        model.Entries = new() {new("b")};
        model.CheckedEntries.Should().BeEmpty();
        count.Should().Be(1);

        oldEntries.Add(new("c"));
        count.Should().Be(1, "changes to the previous collection are no longer tracked");
    }

    /// <summary>
    /// Records the events raised by <paramref name="model"/> from now on.
    /// </summary>
    private static List<string> RecordEvents<T>(FilteredTreeModel<T> model) where T : INamed
    {
        var events = new List<string>();
        model.Changed += () => events.Add("tree");
        model.SelectedEntryChanged += () => events.Add("selected");
        model.CheckedEntriesChanged += () => events.Add("checked");
        return events;
    }

    [Fact]
    public void RemovingEntriesClearsSelectionAndCheckState()
    {
        var model = CreateModel("a", "b", "c");
        model.SelectedEntry = model.Entries!["a"];
        model.CheckedEntries.Add(model.Entries["b"]);
        model.CheckedEntries.Add(model.Entries["c"]);
        var events = RecordEvents(model);

        model.Entries.Remove("a");
        model.SelectedEntry.Should().BeNull();
        events.Should().Equal("tree", "selected");

        events.Clear();
        model.Entries.Remove("b");
        model.CheckedEntries.Select(x => x.Name).Should().Equal("c");
        events.Should().Equal("tree", "checked");

        events.Clear();
        model.Entries.Clear();
        model.CheckedEntries.Should().BeEmpty();
        events.Should().Equal("tree", "checked");
    }

    [Fact]
    public void ChangingOtherEntriesKeepsSelectionAndCheckState()
    {
        var model = CreateModel("a", "b", "c");
        model.SelectedEntry = model.Entries!["a"];
        model.CheckedEntries.Add(model.Entries["b"]);
        var events = RecordEvents(model);

        model.Entries.Remove("c");
        model.Entries.Add(new("d"));

        model.SelectedEntry.Should().BeSameAs(model.Entries["a"]);
        model.CheckedEntries.Should().Equal(model.Entries["b"]);
        events.Should().Equal("tree", "tree");
    }

    [Fact]
    public void AllowsRemovingEntriesWhileEnumeratingCheckedEntries()
    {
        var model = CreateModel("a", "b", "c");
        model.CheckedEntries.Add(model.Entries!["a"]);
        model.CheckedEntries.Add(model.Entries["b"]);

        foreach (var entry in model.CheckedEntries)
            model.Entries.Remove(entry);

        model.Entries.Select(x => x.Name).Should().Equal("c");
        model.CheckedEntries.Should().BeEmpty();
    }

    [Fact]
    public void RenamingKeepsSelectionAndCheckState()
    {
        var model = CreateModel("a", "b");
        var entry = model.Entries!["a"];
        model.SelectedEntry = entry;
        model.CheckedEntries.Add(entry);
        var events = RecordEvents(model);

        model.Entries.Rename(entry, "z");
        model.SelectedEntry.Should().BeSameAs(entry);
        model.CheckedEntries.Should().Equal(entry);
        events.Should().Equal("tree");

        entry.Name = "y"; // Without informing the collection
        model.Entries.Add(new("c"));
        model.SelectedEntry.Should().BeSameAs(entry);
        model.CheckedEntries.Should().Equal(entry);
        events.Should().Equal("tree", "tree");
    }

    private record TestRecord : INamed
    {
        public string Name { get; set; } = "";
    }

    [Fact]
    public void RenamingKeepsCheckStateWithValueEquality()
    {
        var entry = new TestRecord {Name = "a"};
        var model = new FilteredTreeModel<TestRecord> {Entries = new() {entry}};
        model.CheckedEntries.Add(entry);

        model.Entries!.Rename(entry, "z");

        model.CheckedEntries.Contains(entry).Should().BeTrue();
        model.Build().Should().ContainSingle().Which.Checked.Should().BeTrue();
    }

    [Fact]
    public void ReplacingWithCloneKeepsSelectionAndCheckState()
    {
        var model = CreateModel("a", "b");
        model.SelectedEntry = model.Entries!["a"];
        model.CheckedEntries.Add(model.Entries["a"]);
        var events = RecordEvents(model);

        var clone = new TestElement("a");
        model.Entries[0] = clone;

        model.SelectedEntry.Should().BeSameAs(clone);
        model.CheckedEntries.Should().Equal(clone);
        events.Should().Equal("tree", "checked");
    }

    [Fact]
    public void RemovingAndAddingAgainDoesNotRestoreState()
    {
        var model = CreateModel("a");
        var entry = model.Entries!["a"];
        model.SelectedEntry = entry;
        model.CheckedEntries.Add(entry);

        model.Entries.Remove(entry);
        model.Entries.Add(entry);

        model.SelectedEntry.Should().BeNull();
        model.CheckedEntries.Should().BeEmpty();
    }

    [Fact]
    public void SettingEntriesUpdatesSelection()
    {
        var model = CreateModel("a", "b");
        model.SelectedEntry = model.Entries!["a"];
        model.CheckedEntries.Add(model.Entries["b"]);
        var events = RecordEvents(model);

        model.Entries = new() {new("a")};
        model.SelectedEntry.Should().BeSameAs(model.Entries["a"]);
        events.Should().Equal("tree", "checked");

        events.Clear();
        model.Entries = new() {new("c")};
        model.SelectedEntry.Should().BeNull();
        events.Should().Equal("tree", "selected");
    }

    [Fact]
    public void TrackChangesCanBePaused()
    {
        var model = CreateModel("a", "b");
        var entries = model.Entries!;
        model.SelectedEntry = entries["a"];
        model.CheckedEntries.Add(entries["b"]);
        var events = RecordEvents(model);

        model.TrackChanges = false;
        entries.Remove("a");
        events.Should().BeEmpty();

        model.TrackChanges = true;
        model.SelectedEntry.Should().BeNull();
        model.CheckedEntries.Should().Equal(entries["b"]);
        events.Should().Equal("tree", "selected");

        events.Clear();
        entries.Remove("b");
        events.Should().Equal("tree", "checked");
    }

    [Fact]
    public void SettingEntriesDoesNotResumeTracking()
    {
        var model = CreateModel("a");
        model.TrackChanges = false;
        model.Entries = new() {new("b")};
        var events = RecordEvents(model);

        model.Entries.Add(new("c"));

        events.Should().BeEmpty();
    }

    private struct TestStruct(string name) : INamed
    {
        public string Name { get; set; } = name;
    }

    [Fact]
    public void SupportsValueTypes()
    {
        var model = new FilteredTreeModel<TestStruct> {Entries = new() {new("a")}};
        var events = RecordEvents(model);

        model.Entries!.Add(new("b"));
        events.Should().Equal("tree");

        model.SelectedEntry = model.Entries["a"];
        model.Entries.Remove("a");
        model.SelectedEntry.Name.Should().BeNull();
        events.Should().Equal("tree", "tree", "selected");
    }
}
