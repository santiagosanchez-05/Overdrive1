using Overdrive.Combat;
using Overdrive.Core;
using UnityEngine;

namespace Overdrive.Scoring
{
    /// <summary>Datos guardados de rendimiento de un nivel (mejor rango, récord y qué faltó para mejorar).</summary>
    public readonly struct LevelRecord
    {
        public readonly bool Completed;
        public readonly int BestScore;
        public readonly string BestGrade;
        public readonly string NextGrade;
        public readonly int PointsToNext;
        public readonly string Tip;

        public LevelRecord(bool completed, int bestScore, string bestGrade, string nextGrade, int pointsToNext, string tip)
        {
            Completed = completed;
            BestScore = bestScore;
            BestGrade = bestGrade ?? "";
            NextGrade = nextGrade ?? "";
            PointsToNext = pointsToNext;
            Tip = tip ?? "";
        }
    }

    /// <summary>
    /// Guarda y consulta los mejores rangos, puntuaciones y consejos de mejora de cada nivel en PlayerPrefs.
    /// Compatible con récords antiguos guardados en "Overdrive.Record.&lt;Escena&gt;".
    /// </summary>
    public static class LevelRecords
    {
        private const string LegacyScorePrefix = "Overdrive.Record.";
        private const string GradePrefix = "Overdrive.Grade.";
        private const string NextGradePrefix = "Overdrive.NextGrade.";
        private const string MissingPtsPrefix = "Overdrive.MissingPts.";
        private const string TipPrefix = "Overdrive.Tip.";
        private const string TipEnPrefix = "Overdrive.TipEn.";

        private static readonly string[] GradeOrder = { "D", "C", "B", "A", "S" };

        /// <summary>Orden numérico del rango (D=1 .. S=5, sin completar=0).</summary>
        public static int GradeValue(string grade)
        {
            if (string.IsNullOrEmpty(grade)) return 0;
            for (int i = 0; i < GradeOrder.Length; i++)
                if (GradeOrder[i] == grade) return i + 1;
            return 0;
        }

        /// <summary>Guarda el resultado de un nivel de combate (Level01–Level03).</summary>
        public static void SaveCombat(string sceneName, ScoreSummary summary, ScoreState state, float elapsed, int enemyCount)
        {
            if (string.IsNullOrEmpty(sceneName) || summary == null) return;

            int prevScore = PlayerPrefs.GetInt(LegacyScorePrefix + sceneName, 0);
            string prevGrade = PlayerPrefs.GetString(GradePrefix + sceneName, "");

            bool betterScore = summary.Total >= prevScore;
            bool betterGrade = GradeValue(summary.Grade) > GradeValue(prevGrade);
            bool sameGradeBetterScore = GradeValue(summary.Grade) == GradeValue(prevGrade) && betterScore;

            if (betterScore) PlayerPrefs.SetInt(LegacyScorePrefix + sceneName, summary.Total);

            if (string.IsNullOrEmpty(prevGrade) || betterGrade || sameGradeBetterScore)
            {
                ComputeCombatNextBoth(summary, state, elapsed, enemyCount, out string nextGrade, out int missingPts, out string tipEs, out string tipEn);
                PlayerPrefs.SetString(GradePrefix + sceneName, summary.Grade);
                PlayerPrefs.SetString(NextGradePrefix + sceneName, nextGrade);
                PlayerPrefs.SetInt(MissingPtsPrefix + sceneName, missingPts);
                PlayerPrefs.SetString(TipPrefix + sceneName, tipEs);
                PlayerPrefs.SetString(TipEnPrefix + sceneName, tipEn);
            }
            PlayerPrefs.Save();
        }

        /// <summary>Guarda el resultado de la persecución (Level04) con rango basado en bajas y salud del coche.</summary>
        public static LevelRecord SaveChase(string sceneName, float health01, int kills, int totalSpawned)
        {
            health01 = Mathf.Clamp01(health01);
            int score = kills * 600 + Mathf.RoundToInt(health01 * 5000f) + 2000;
            string grade = ChaseGradeFor(health01, kills);
            ComputeChaseNextBoth(grade, health01, kills, out string nextGrade, out int missingPts, out string tipEs, out string tipEn);

            int prevScore = PlayerPrefs.GetInt(LegacyScorePrefix + sceneName, 0);
            string prevGrade = PlayerPrefs.GetString(GradePrefix + sceneName, "");
            bool betterScore = score >= prevScore;
            bool betterGrade = GradeValue(grade) > GradeValue(prevGrade);
            bool sameGradeBetterScore = GradeValue(grade) == GradeValue(prevGrade) && betterScore;

            if (betterScore) PlayerPrefs.SetInt(LegacyScorePrefix + sceneName, score);
            if (string.IsNullOrEmpty(prevGrade) || betterGrade || sameGradeBetterScore)
            {
                PlayerPrefs.SetString(GradePrefix + sceneName, grade);
                PlayerPrefs.SetString(NextGradePrefix + sceneName, nextGrade);
                PlayerPrefs.SetInt(MissingPtsPrefix + sceneName, missingPts);
                PlayerPrefs.SetString(TipPrefix + sceneName, tipEs);
                PlayerPrefs.SetString(TipEnPrefix + sceneName, tipEn);
            }
            PlayerPrefs.Save();
            return new LevelRecord(true, score, grade, nextGrade, missingPts, Loc.Pick(tipEs, tipEn));
        }

        /// <summary>Carga el mejor registro guardado de una escena (incluye récords heredados anteriores).</summary>
        public static LevelRecord Load(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName)) return default;
            int score = PlayerPrefs.GetInt(LegacyScorePrefix + sceneName, 0);
            string grade = PlayerPrefs.GetString(GradePrefix + sceneName, "");
            string nextGrade = PlayerPrefs.GetString(NextGradePrefix + sceneName, "");
            int missing = PlayerPrefs.GetInt(MissingPtsPrefix + sceneName, 0);
            string tipEs = PlayerPrefs.GetString(TipPrefix + sceneName, "");
            string tipEn = PlayerPrefs.GetString(TipEnPrefix + sceneName, "");

            // Compatibilidad con récords guardados antes de registrar el rango explícitamente.
            if (string.IsNullOrEmpty(grade) && score > 0)
            {
                int enemies = DefaultEnemyCount(sceneName);
                if (enemies > 0)
                {
                    grade = ScoreRules.GradeFor(score, enemies);
                    ComputePointsToNext(score, enemies, grade, out nextGrade, out missing);
                }
                else
                {
                    grade = score >= 10000 ? "S" : score >= 7500 ? "A" : "B";
                    nextGrade = NextRankAbove(grade);
                }
            }

            string tip;
            if (Loc.IsEnglish)
            {
                tip = !string.IsNullOrEmpty(tipEn) ? tipEn : GenericTipEnFor(sceneName, grade, nextGrade, missing);
            }
            else
            {
                tip = !string.IsNullOrEmpty(tipEs) ? tipEs : GenericTipEsFor(sceneName, grade, nextGrade, missing);
            }

            bool completed = !string.IsNullOrEmpty(grade) || score > 0;
            return new LevelRecord(completed, score, grade, nextGrade, missing, tip);
        }

        /// <summary>Mejor rango obtenido entre todos los niveles indicados y cuántos han sido completados.</summary>
        public static string BestOverall(string[] scenes, out int completedCount)
        {
            completedCount = 0;
            string best = "";
            int bestVal = 0;
            if (scenes == null) return best;
            for (int i = 0; i < scenes.Length; i++)
            {
                LevelRecord rec = Load(scenes[i]);
                if (!rec.Completed) continue;
                completedCount++;
                int v = GradeValue(rec.BestGrade);
                if (v > bestVal)
                {
                    bestVal = v;
                    best = rec.BestGrade;
                }
            }
            return best;
        }

        /// <summary>Calcula qué faltó para el siguiente rango en el idioma activo (para la pantalla final).</summary>
        public static void ComputeCombatNext(ScoreSummary summary, ScoreState state, float elapsed, int enemyCount,
            out string nextGrade, out int missingPoints, out string tip)
        {
            ComputeCombatNextBoth(summary, state, elapsed, enemyCount, out nextGrade, out missingPoints, out string tipEs, out string tipEn);
            tip = Loc.Pick(tipEs, tipEn);
        }

        private static void ComputeCombatNextBoth(ScoreSummary summary, ScoreState state, float elapsed, int enemyCount,
            out string nextGrade, out int missingPoints, out string tipEs, out string tipEn)
        {
            ComputePointsToNext(summary.Total, enemyCount, summary.Grade, out nextGrade, out missingPoints);
            if (string.IsNullOrEmpty(nextGrade))
            {
                tipEs = "¡Rango máximo alcanzado! Nivel dominado.";
                tipEn = "Max rank achieved! Level mastered.";
                return;
            }

            float par = Mathf.Max(1, enemyCount) * ScoreRules.ParSecondsPerEnemy;
            bool slow = elapsed > par * 0.72f;
            bool lowCombo = state != null && state.BestCombo < Mathf.Min(4, Mathf.Max(2, enemyCount / 2));
            bool lowVariety = state != null && state.DistinctCauses < 3;
            bool lowStealth = state != null && state.StealthKills == 0;

            string adviceEs, adviceEn;
            if (lowCombo && lowVariety)
            {
                adviceEs = "Encadena combos más largos y varía bajas (melee, disparo, remate).";
                adviceEn = "Chain longer combos and mix up kill styles (melee, gunfire, finishers).";
            }
            else if (lowCombo)
            {
                adviceEs = "Encadena bajas más rápido para multiplicar el combo.";
                adviceEn = "Chain kills faster to build a higher combo multiplier.";
            }
            else if (slow)
            {
                adviceEs = "Termina el nivel más rápido para ganar bonus de tiempo.";
                adviceEn = "Finish the level faster to earn a bigger time bonus.";
            }
            else if (lowVariety)
            {
                adviceEs = "Varía los tipos de baja (cuerpo a cuerpo, disparo, remate o espalda).";
                adviceEn = "Mix up your kill styles (melee, gunfire, finishers, or backstabs).";
            }
            else if (lowStealth)
            {
                adviceEs = "Suma bajas en sigilo (Ctrl) para obtener bonus extra.";
                adviceEn = "Score stealth kills (Ctrl) for extra bonus points.";
            }
            else
            {
                adviceEs = "Mantén combos altos y mejora tu tiempo final.";
                adviceEn = "Keep high combos going and beat your clear time.";
            }

            string pts = FormatPoints(missingPoints);
            tipEs = $"Te faltaron +{pts} pts para rango {nextGrade} · {adviceEs}";
            tipEn = $"Needed +{pts} more pts for {nextGrade} rank · {adviceEn}";
        }

        private static void ComputePointsToNext(int total, int enemyCount, string currentGrade, out string nextGrade, out int missingPoints)
        {
            nextGrade = NextRankAbove(currentGrade);
            missingPoints = 0;
            if (string.IsNullOrEmpty(nextGrade)) return;

            float reference = Mathf.Max(1, enemyCount) * ScoreRules.GradeReferencePerEnemy;
            foreach (var (g, ratio) in ScoreRules.Grades)
            {
                if (g == nextGrade)
                {
                    int target = Mathf.CeilToInt(reference * ratio);
                    missingPoints = Mathf.Max(100, target - total);
                    return;
                }
            }
        }

        private static string ChaseGradeFor(float health01, int kills)
        {
            if (health01 >= 0.70f && kills >= 7) return "S";
            if (health01 >= 0.50f && kills >= 5) return "A";
            if (health01 >= 0.30f && kills >= 3) return "B";
            if (health01 >= 0.15f) return "C";
            return "D";
        }

        private static void ComputeChaseNextBoth(string grade, float health01, int kills,
            out string nextGrade, out int missingPoints, out string tipEs, out string tipEn)
        {
            nextGrade = NextRankAbove(grade);
            missingPoints = 0;
            if (string.IsNullOrEmpty(nextGrade))
            {
                tipEs = "¡Rango máximo alcanzado! Huida impecable.";
                tipEn = "Max rank achieved! Flawless getaway.";
                return;
            }

            int hpPct = Mathf.RoundToInt(health01 * 100f);
            if (nextGrade == "S")
            {
                bool needHp = health01 < 0.70f;
                bool needKills = kills < 7;
                if (needHp && needKills)
                {
                    tipEs = "Para rango S: llega con ≥70% de vida del coche y destruye al menos 7 camionetas.";
                    tipEn = "For S rank: finish with ≥70% car health and wreck at least 7 trucks.";
                }
                else if (needHp)
                {
                    tipEs = $"Para rango S: llega con ≥70% de vida (llegaste con {hpPct}%).";
                    tipEn = $"For S rank: finish with ≥70% car health (you finished with {hpPct}%).";
                }
                else
                {
                    tipEs = $"Para rango S: destruye al menos 7 camionetas (destruiste {kills}).";
                    tipEn = $"For S rank: wreck at least 7 trucks (you wrecked {kills}).";
                }
            }
            else if (nextGrade == "A")
            {
                bool needHp = health01 < 0.50f;
                bool needKills = kills < 5;
                if (needHp && needKills)
                {
                    tipEs = "Para rango A: conserva ≥50% de vida del coche y destruye 5+ camionetas.";
                    tipEn = "For A rank: keep ≥50% car health and wreck 5+ trucks.";
                }
                else if (needHp)
                {
                    tipEs = $"Para rango A: esquiva más embestidas y llega con ≥50% de vida ({hpPct}%).";
                    tipEn = $"For A rank: dodge more rams and finish with ≥50% car health ({hpPct}%).";
                }
                else
                {
                    tipEs = $"Para rango A: destruye al menos 5 camionetas (destruiste {kills}).";
                    tipEn = $"For A rank: wreck at least 5 trucks (you wrecked {kills}).";
                }
            }
            else if (nextGrade == "B")
            {
                tipEs = "Para rango B: llega con ≥30% de vida del coche y destruye al menos 3 camionetas.";
                tipEn = "For B rank: finish with ≥30% car health and wreck at least 3 trucks.";
            }
            else
            {
                tipEs = "Para rango C: esquiva las ráfagas y embestidas para llegar con ≥15% de vida.";
                tipEn = "For C rank: dodge gunfire and rams to finish with ≥15% car health.";
            }
        }

        private static string NextRankAbove(string grade)
        {
            switch (grade)
            {
                case "D": return "C";
                case "C": return "B";
                case "B": return "A";
                case "A": return "S";
                default: return "";
            }
        }

        private static string GenericTipEsFor(string sceneName, string grade, string nextGrade, int missingPts)
        {
            if (string.IsNullOrEmpty(nextGrade)) return "¡Rango máximo alcanzado! Nivel dominado.";
            if (DefaultEnemyCount(sceneName) == 0)
                return $"Conserva más vida del coche y destruye más camionetas para alcanzar rango {nextGrade}.";
            return $"Faltan +{FormatPoints(missingPts)} pts para rango {nextGrade} · Encadena combos altos, ve más rápido y varía bajas.";
        }

        private static string GenericTipEnFor(string sceneName, string grade, string nextGrade, int missingPts)
        {
            if (string.IsNullOrEmpty(nextGrade)) return "Max rank achieved! Level mastered.";
            if (DefaultEnemyCount(sceneName) == 0)
                return $"Keep more car health and wreck more trucks to reach {nextGrade} rank.";
            return $"Need +{FormatPoints(missingPts)} more pts for {nextGrade} rank · Chain higher combos, clear faster, and mix up kill styles.";
        }

        private static int DefaultEnemyCount(string sceneName)
        {
            switch (sceneName)
            {
                case "Level01": return 12;
                case "Level02": return 21;
                case "Level03": return 10;
                default: return 0;
            }
        }

        public static string FormatPoints(int points)
        {
            string digits = System.Math.Abs(points).ToString();
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < digits.Length; i++)
            {
                if (i > 0 && (digits.Length - i) % 3 == 0) sb.Append('.');
                sb.Append(digits[i]);
            }
            return sb.ToString();
        }
    }
}
