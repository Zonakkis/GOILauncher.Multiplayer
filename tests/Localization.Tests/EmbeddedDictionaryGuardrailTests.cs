using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using FluentAssertions;
using GOILauncher.Multiplayer.Localization;
using NUnit.Framework;

namespace Localization.Tests;

[TestFixture]
public class EmbeddedDictionaryGuardrailTests
{
    [Test]
    public void EmbeddedDictionaries_AllSupportedLanguages_HaveMatchingKeysNonEmptyValuesAndConsistentPlaceholders()
    {
        LocalizationCatalog catalog = LocalizationCatalog.LoadEmbedded(initialSetting: AppLanguage.ZhCn);

        ReadOnlyCollection<string> baselineKeys = catalog.GetKeys(AppLanguage.Default);
        baselineKeys.Should().NotBeEmpty("默认语言词典不应为空");

        for (int i = 0; i < AppLanguage.SupportedLanguages.Count; i++)
        {
            string lang = AppLanguage.SupportedLanguages[i].Code;
            ReadOnlyCollection<string> keys = catalog.GetKeys(lang);

            keys.Should().BeEquivalentTo(
                baselineKeys,
                $"语言 '{lang}' 的 key 集合必须与基线 '{AppLanguage.Default}' 完全一致");

            foreach (string key in baselineKeys)
            {
                catalog.TryGetExact(AppLanguage.Default, key, out string baseValue).Should().BeTrue();
                catalog.TryGetExact(lang, key, out string targetValue).Should().BeTrue();

                string.IsNullOrWhiteSpace(targetValue)
                    .Should().BeFalse($"语言 '{lang}' 的 key '{key}' 不能为空白");

                HashSet<int> basePlaceholders = ExtractPlaceholderIndices(baseValue, AppLanguage.Default, key);
                HashSet<int> targetPlaceholders = ExtractPlaceholderIndices(targetValue, lang, key);

                targetPlaceholders.Should().BeEquivalentTo(
                    basePlaceholders,
                    $"语言 '{lang}' 的 key '{key}' 占位符集合必须与 '{AppLanguage.Default}' 一致");

                if (targetPlaceholders.Count > 0)
                {
                    int maxIndex = 0;
                    foreach (int idx in targetPlaceholders)
                    {
                        if (idx > maxIndex)
                            maxIndex = idx;
                    }

                    object[] dummyArgs = new object[maxIndex + 1];
                    for (int a = 0; a < dummyArgs.Length; a++)
                        dummyArgs[a] = a;

                    Action formatAct = () => string.Format(CultureInfo.InvariantCulture, targetValue, dummyArgs);
                    formatAct.Should().NotThrow($"语言 '{lang}' 的 key '{key}' 必须能通过 string.Format 校验");
                }
            }
        }
    }

    private static HashSet<int> ExtractPlaceholderIndices(string template, string language, string key)
    {
        var indices = new HashSet<int>();
        int i = 0;
        while (i < template.Length)
        {
            char ch = template[i];
            if (ch == '{')
            {
                if (i + 1 < template.Length && template[i + 1] == '{')
                {
                    i += 2;
                    continue;
                }

                int end = template.IndexOf('}', i + 1);
                end.Should().BeGreaterThan(i, $"语言 '{language}' 的 key '{key}' 存在未闭合的 '{{'");

                string token = template.Substring(i + 1, end - i - 1);
                int sep = token.IndexOfAny(new[] { ',', ':' });
                string indexPart = sep >= 0 ? token.Substring(0, sep) : token;

                int.TryParse(indexPart, NumberStyles.None, CultureInfo.InvariantCulture, out int index)
                    .Should().BeTrue($"语言 '{language}' 的 key '{key}' 占位符 '{{{token}}}' 索引无效");

                indices.Add(index);
                i = end + 1;
                continue;
            }

            if (ch == '}')
            {
                if (i + 1 < template.Length && template[i + 1] == '}')
                {
                    i += 2;
                    continue;
                }

                Assert.Fail($"语言 '{language}' 的 key '{key}' 存在未转义的 '}}'");
            }

            i++;
        }

        return indices;
    }
}
