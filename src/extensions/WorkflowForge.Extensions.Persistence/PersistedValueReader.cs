using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace WorkflowForge.Extensions.Persistence
{
    /// <summary>
    /// Reads persistence metadata whose CLR type may have changed in storage. JSON serializers commonly
    /// return <c>long</c>, object lists, or element wrappers where an <c>int</c> or <c>List&lt;int&gt;</c> was saved.
    /// </summary>
    internal static class PersistedValueReader
    {
        internal static string? ReadText(object? value)
        {
            var text = value?.ToString();
            return string.IsNullOrWhiteSpace(text) ? null : text;
        }

        internal static bool TryReadGuid(object? value, out Guid result)
        {
            if (value is Guid guid)
            {
                result = guid;
                return true;
            }

            return Guid.TryParse(value?.ToString(), out result);
        }

        /// <exception cref="InvalidOperationException">Thrown when the value cannot be read as a list of indices.</exception>
        internal static List<int> ReadIndices(object? value)
        {
            var indices = new List<int>();
            if (value == null)
            {
                return indices;
            }

            if (value is IEnumerable items && value is not string)
            {
                foreach (var item in items)
                {
                    indices.Add(ReadIndex(item));
                }

                return indices;
            }

            var text = value.ToString()?.Trim() ?? string.Empty;
            if (text.Length < 2 || text[0] != '[' || text[text.Length - 1] != ']')
            {
                throw Unreadable(value);
            }

            var parts = text.Substring(1, text.Length - 2).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            indices.AddRange(parts.Where(part => !string.IsNullOrWhiteSpace(part)).Select(ReadIndex));
            return indices;
        }

        private static int ReadIndex(object? value)
        {
            if (value is int index)
            {
                return index;
            }

            var text = Convert.ToString(value, CultureInfo.InvariantCulture);
            if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
            {
                return parsed;
            }

            throw Unreadable(value);
        }

        // Ignoring unreadable indices would skip steps that were undone, so fail instead.
        private static InvalidOperationException Unreadable(object? value)
        {
            return new InvalidOperationException(
                $"The snapshot's compensated step list could not be read (type '{value?.GetType().FullName ?? "null"}'). " +
                "Resuming could skip steps that were undone.");
        }
    }
}