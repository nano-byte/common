// Copyright Bastian Eicher
// Licensed under the MIT License

namespace NanoByte.Common.Undo;

/// <summary>
/// Contains test methods for <see cref="CommandManager{T}"/>.
/// </summary>
public class CommandManagerTest
{
    /// <summary>
    /// Appends a character to a <see cref="List{T}"/>. Can be made to fail.
    /// </summary>
    private sealed class MockCommand(List<string> target, string value) : SimpleCommand
    {
        public bool Fail { get; set; }

        protected override void OnExecute()
        {
            if (Fail) throw new IOException("Test");
            target.Add(value);
        }

        protected override void OnUndo()
        {
            if (Fail) throw new IOException("Test");
            target.RemoveAt(target.Count - 1);
        }
    }

    private readonly List<string> _target = [];
    private readonly ICommandManager<List<string>> _manager;

    public CommandManagerTest()
    {
        _manager = CommandManager.For(_target);
    }

    [Fact]
    public void TestUndoRedo()
    {
        _manager.Execute(new MockCommand(_target, "a"));
        _manager.Execute(new MockCommand(_target, "b"));
        _target.Should().Equal("a", "b");

        _manager.Undo();
        _target.Should().Equal("a");
        (_manager.UndoEnabled, _manager.RedoEnabled).Should().Be((true, true));

        _manager.Undo();
        _target.Should().BeEmpty();
        (_manager.UndoEnabled, _manager.RedoEnabled).Should().Be((false, true));

        _manager.Redo();
        _manager.Redo();
        _target.Should().Equal("a", "b");
        (_manager.UndoEnabled, _manager.RedoEnabled).Should().Be((true, false));
    }

    [Fact]
    public void TestRetryFailedUndo()
    {
        var command = new MockCommand(_target, "b");
        _manager.Execute(new MockCommand(_target, "a"));
        _manager.Execute(command);

        command.Fail = true;
        _manager.Invoking(x => x.Undo()).Should().Throw<IOException>();
        _target.Should().Equal("a", "b");
        (_manager.UndoEnabled, _manager.RedoEnabled).Should().Be((true, false));

        command.Fail = false;
        _manager.Undo();
        _target.Should().Equal("a");
        _manager.Undo();
        _target.Should().BeEmpty();
        (_manager.UndoEnabled, _manager.RedoEnabled).Should().Be((false, true));
    }

    [Fact]
    public void TestRetryFailedRedo()
    {
        var command = new MockCommand(_target, "a");
        _manager.Execute(command);
        _manager.Execute(new MockCommand(_target, "b"));
        _manager.Undo();
        _manager.Undo();

        command.Fail = true;
        _manager.Invoking(x => x.Redo()).Should().Throw<IOException>();
        _target.Should().BeEmpty();
        (_manager.UndoEnabled, _manager.RedoEnabled).Should().Be((false, true));

        command.Fail = false;
        _manager.Redo();
        _target.Should().Equal("a");
        _manager.Redo();
        _target.Should().Equal("a", "b");
        (_manager.UndoEnabled, _manager.RedoEnabled).Should().Be((true, false));
    }
}
