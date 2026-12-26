namespace FindIt.Search;

public static class FuzzyMatcher
{
    public static int MaxAllowedDistance(int tokenLength) => tokenLength switch
    {
        < 3 => 0,
        <= 6 => 1,
        _ => 2
    };

    public static double ScoreFilename(string queryToken, string fileName)
    {
        if (queryToken.Length < 3 || string.IsNullOrEmpty(fileName)) return 0;
        int maxDist = MaxAllowedDistance(queryToken.Length);

        string stem = System.IO.Path.GetFileNameWithoutExtension(fileName);
        double best = ScoreTokenAgainstTarget(queryToken, stem, maxDist);

        // Also compare against individual identifier words split on _, -, ., space
        var parts = stem.Split(['_', '-', '.', ' '], StringSplitOptions.RemoveEmptyEntries);
        foreach (var part in parts)
        {
            double s = ScoreTokenAgainstTarget(queryToken, part, maxDist);
            if (s > best) best = s;
        }

        return best;
    }

    private static double ScoreTokenAgainstTarget(string query, string target, int maxDist)
    {
        if (Math.Abs(query.Length - target.Length) > maxDist) return 0;

        int dist = DamerauLevenshtein(query.ToLowerInvariant(), target.ToLowerInvariant(), maxDist);
        if (dist > maxDist) return 0;

        int maxLen = Math.Max(query.Length, target.Length);
        double score = 1.0 - (double)dist / maxLen;
        if (query[0].ToString().Equals(target[0].ToString(), StringComparison.OrdinalIgnoreCase))
        {
            score += 0.1;
        }
        return score;
    }

    public static int DamerauLevenshtein(string a, string b, int maxDist)
    {
        int n = a.Length;
        int m = b.Length;
        if (Math.Abs(n - m) > maxDist) return maxDist + 1;

        var d = new int[n + 1, m + 1];
        for (int i = 0; i <= n; i++) d[i, 0] = i;
        for (int j = 0; j <= m; j++) d[0, j] = j;

        for (int i = 1; i <= n; i++)
        {
            int rowMin = int.MaxValue;
            for (int j = 1; j <= m; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                int val = Math.Min(
                    Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1),
                    d[i - 1, j - 1] + cost);

                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                {
                    val = Math.Min(val, d[i - 2, j - 2] + cost);
                }

                d[i, j] = val;
                if (val < rowMin) rowMin = val;
            }
            if (rowMin > maxDist) return maxDist + 1;
        }

        return d[n, m];
    }
}
