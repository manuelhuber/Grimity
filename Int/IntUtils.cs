using System;
using System.Text;
using Unity.Mathematics;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Grimity.Int {
public static class IntUtils {
    private static readonly int[] RomanNumeralValues = { 1000, 900, 500, 400, 100, 90, 50, 40, 10, 9, 5, 4, 1 };

    private static readonly string[] RomanNumeralSymbols =
        { "M", "CM", "D", "CD", "C", "XC", "L", "XL", "X", "IX", "V", "IV", "I" };

    public static int Clamp0(this int value) {
        return value < 0 ? 0 : value;
    }

    public static bool Within(this int value, Vector2Int range) {
        return value >= range.x && value <= range.y;
    }

    public static int GetRandomElement(this int2 range) {
        return Random.Range(range.x, range.y + 1);
    }

    public static string ToRomanNumeral(this int value) {
        if (value < 1 || value > 3999) {
            throw new ArgumentOutOfRangeException(nameof(value), value, "Roman numerals go from 1 to 3999");
        }

        var numeral = new StringBuilder();
        for (var i = 0; i < RomanNumeralValues.Length; i++) {
            while (value >= RomanNumeralValues[i]) {
                numeral.Append(RomanNumeralSymbols[i]);
                value -= RomanNumeralValues[i];
            }
        }

        return numeral.ToString();
    }
}
}