using System.Linq;
using Xunit;

namespace VectorRumble.Tests
{
    public class ScoreboardTests
    {
        [Fact]
        public void Whoever_left_comes_after_everyone_who_stayed_whatever_their_score()
        {
            var order = ScoreLine.Order(new[]
            {
                new ScoreLine { Name = "quitter", Score = 9, Left = true },
                new ScoreLine { Name = "second", Score = 1 },
                new ScoreLine { Name = "first", Score = 4 },
                new ScoreLine { Name = "early", Score = 2, Left = true },
            });

            Assert.Equal(new[] { "first", "second", "quitter", "early" }, order.Select(l => l.Name));
        }
    }
}
