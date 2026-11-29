using Microsoft.Xna.Framework;
using Xunit;

namespace VectorRumble.Tests
{
    public class RematchTests
    {
        [Fact]
        public void A_ship_from_the_last_match_starts_the_next_with_no_score()
        {
            var world = new World(new Vector2(1280, 720)) { SelectedArena = new Arena { Walls = new Vector2[0] } };
            typeof(ShipManager).GetField("ships", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                .SetValue(world.ShipManager, new Ship[0]);
            var ship = new Ship { World = world, Selected = true };
            ship.PlayGame();
            ship.Score = 10;

            ship.ResetForNewGame();
            ship.PlayGame();

            Assert.True(ship.Playing);
            Assert.False(ship.Dead);
            Assert.Equal(0, ship.Score);
        }
    }
}
