using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Labryothek.Core;

namespace Labryothek.Test;

[TestClass]
public class LanguageTests
{
    private static string Game([CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here)!, "..", "Labryothek");

    [TestMethod]
    public void EveryTextIsThereInEveryLanguage()
    {
        var texts = JsonSerializer.Deserialize<Dictionary<string, string[]>>(File.ReadAllText(Path.Combine(Game(), "languages.json")))!;
        int languages = texts["#codes"].Length;
        static string Parts(string text) => string.Join(",", Regex.Matches(text, @"\{\d}").Select(m => m.Value).Distinct().Order());
        foreach (var (text, others) in texts)
        {
            Assert.AreEqual(languages, others.Length, text);
            foreach (string other in others)
            {
                Assert.IsFalse(string.IsNullOrWhiteSpace(other), text);
                Assert.AreEqual(Parts(text), Parts(other), $"{text}: {other}");
            }
        }
    }

    [TestMethod]
    public void WhatTheGameSaysIsTranslated()
    {
        var texts = JsonSerializer.Deserialize<Dictionary<string, string[]>>(File.ReadAllText(Path.Combine(Game(), "languages.json")))!;
        foreach (string file in Directory.GetFiles(Game(), "*.cs").Where(f => !f.EndsWith("Checks.cs")))
            foreach (Match line in Regex.Matches(File.ReadAllText(file), @"(notice\.Show|prompt\.Show|Languages\.Say|Text = |Line)\(?.*"))
                foreach (Match text in Regex.Matches(line.Value, "(?<!\\$)\"([A-Z][a-z]+ [^\"$]*)\""))
                    Assert.IsTrue(texts.ContainsKey(Regex.Unescape(text.Groups[1].Value)), $"{Path.GetFileName(file)}: {text.Groups[1].Value}");
        foreach (Match page in Regex.Matches(File.ReadAllText(Path.Combine(Game(), "Diary.cs")), "^        \"(.+)\",?\r?$", RegexOptions.Multiline))
            Assert.IsTrue(texts.ContainsKey(page.Groups[1].Value), page.Groups[1].Value);
        // The problems of a maze come from the core
        foreach (string file in new[] { "LevelBuilder.cs", "Halls.cs", "Draft.cs" })
            foreach (Match text in Regex.Matches(File.ReadAllText(Path.Combine(Game(), "..", "Labryothek.Core", file)), "(?:message = |return |[?:] )\"([A-Z][^\"]+)\""))
                Assert.IsTrue(texts.ContainsKey(text.Groups[1].Value), text.Groups[1].Value);
        foreach (string text in Story.Chapters.SelectMany(c => new[] { c.Title, c.Text, c.Ending }).OfType<string>().Concat(Deeds.All.SelectMany(d => new[] { d.Title, d.Text })))
            Assert.IsTrue(texts.ContainsKey(text), text);
    }
}
