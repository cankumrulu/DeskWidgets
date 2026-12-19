using System.Globalization;

namespace DeskWidgets.Core;

/// <summary>+ − * / ^ % ve parantezli basit ifadeleri hesaplar. Ondalık için virgül ya da nokta.</summary>
public static class Calculator
{
    public static double? Evaluate(string input)
    {
        var text = input.Replace(" ", "").Replace(',', '.').Replace('x', '*').Replace('÷', '/');
        // Tek bir sayı ya da işlem içermeyen metin hesap sayılmaz.
        if (text.Length == 0 || text.IndexOfAny(new[] { '+', '-', '*', '/', '^', '%' }, 1) < 0) return null;

        int position = 0, depth = 0;
        try
        {
            var result = Sum();
            return position == text.Length && double.IsFinite(result) ? result : null;
        }
        catch (FormatException)
        {
            return null;
        }

        double Sum()
        {
            var value = Product();
            while (Peek() is '+' or '-')
                value = text[position++] == '+' ? value + Product() : value - Product();
            return value;
        }

        double Product()
        {
            var value = Power();
            while (Peek() is '*' or '/')
                value = text[position++] == '*' ? value * Power() : value / Power();
            return value;
        }

        double Power()
        {
            var value = Unary();
            if (Peek() != '^') return value;
            position++;
            return Math.Pow(value, Power());
        }

        double Unary()
        {
            if (++depth > 64) throw new FormatException();
            double value;
            if (Peek() == '-')
            {
                position++;
                value = -Unary();
            }
            else if (Peek() == '(')
            {
                position++;
                value = Sum();
                if (Peek() != ')') throw new FormatException();
                position++;
            }
            else
            {
                int start = position;
                while (char.IsAsciiDigit(Peek()) || Peek() == '.') position++;
                value = double.Parse(text[start..position], CultureInfo.InvariantCulture);
            }
            // "200*%18" değil, "18%" = 0,18.
            if (Peek() == '%')
            {
                position++;
                value /= 100;
            }
            depth--;
            return value;
        }

        char Peek() => position < text.Length ? text[position] : '\0';
    }
}
