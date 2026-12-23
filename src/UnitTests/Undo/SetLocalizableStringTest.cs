// Copyright Bastian Eicher
// Licensed under the MIT License

using System.Globalization;

namespace NanoByte.Common.Undo;

/// <summary>
/// Contains test methods for <see cref="SetLocalizableString"/>.
/// </summary>
public class SetLocalizableStringTest
{
    /// <summary>
    /// Makes sure <see cref="SetLocalizableString"/> correctly performs executions and undos.
    /// </summary>
    [Fact]
    public void TestExecute()
    {
        var collection = new LocalizableStringCollection
        {
            "neutralValue1",
            {"en-US", "americaValue1"}
        };

        var neutralCommand = new SetLocalizableString(collection, new LocalizableString {Value = "neutralValue2"});
        var americanCommand = new SetLocalizableString(collection, new LocalizableString {Language = new CultureInfo("en-US"), Value = "americaValue2"});

        neutralCommand.Execute();
        collection.GetExactLanguage(LocalizableString.DefaultLanguage)
                  .Should().Be("neutralValue2", because: "Unspecified language should default to English generic");

        neutralCommand.Undo();
        collection.GetExactLanguage(LocalizableString.DefaultLanguage)
                  .Should().Be("neutralValue1", because: "Unspecified language should default to English generic");

        americanCommand.Execute();
        collection.GetExactLanguage(new CultureInfo("en-US"))
                  .Should().Be("americaValue2");

        americanCommand.Undo();
        collection.GetExactLanguage(new CultureInfo("en-US"))
                  .Should().Be("americaValue1");
    }

    /// <summary>
    /// Makes sure undoing <see cref="SetLocalizableString"/> restores the original instances and their order.
    /// </summary>
    [Theory]
    [InlineData("new")]
    [InlineData(null)]
    public void TestUndoRestoresOriginalEntries(string? newValue)
    {
        var german = new CultureInfo("de");
        LocalizableString[] original =
        [
            new() {Language = german, Value = "a"},
            new() {Value = "b"},
            new() {Language = german, Value = "c"},
            new() {Language = new CultureInfo("fr"), Value = "d"}
        ];
        var collection = new LocalizableStringCollection();
        collection.AddRange(original);
        var command = new SetLocalizableString(collection, new LocalizableString {Language = german, Value = newValue});

        for (int i = 0; i < 2; i++) // Undo and redo
        {
            command.Execute();
            collection.GetExactLanguage(german).Should().Be(newValue);

            command.Undo();
            collection.Should().HaveCount(original.Length);
            for (int j = 0; j < original.Length; j++)
                collection[j].Should().BeSameAs(original[j]);
        }
    }

    /// <summary>
    /// Makes sure undoing <see cref="SetLocalizableString"/> removes an entry for a language that was not present before.
    /// </summary>
    [Fact]
    public void TestUndoNewLanguage()
    {
        var collection = new LocalizableStringCollection {"a"};
        var command = new SetLocalizableString(collection, new LocalizableString {Language = new CultureInfo("de"), Value = "b"});

        command.Execute();
        collection.Should().HaveCount(2);

        command.Undo();
        collection.Should().ContainSingle().Which.Value.Should().Be("a");
    }
}
