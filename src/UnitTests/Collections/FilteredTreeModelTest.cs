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
}
