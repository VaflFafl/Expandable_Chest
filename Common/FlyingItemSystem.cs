using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.ModLoader;
using Terraria.UI;

namespace ExpandChest.Common
{
    /// Анимация "предмет летит в сундук" (как у ванильного Quick Stack).
    public class FlyingItemSystem : ModSystem
    {
        private struct Fly
        {
            public int Type;
            public Vector2 Start, End;
            public int Delay, Time, Duration;
            public float Spin;
        }

        private static readonly List<Fly> flies = new();
        private const int MaxFlies = 120;
        public const int MaxFlightTicks = 27;   // 22 + до 5 случайных

        /// start/end в мировых координатах; delay в тиках (для "очереди" предметов).
        public static void Spawn(int type, Vector2 start, Vector2 end, int delay)
        {
            if (Main.dedServ || type <= 0 || flies.Count >= MaxFlies) return;
            flies.Add(new Fly
            {
                Type = type,
                Start = start,
                End = end,
                Delay = delay,
                Duration = 22 + Main.rand.Next(6),
                Spin = Main.rand.NextFloat(-0.25f, 0.25f)
            });
        }

        public override void Unload() => flies.Clear();
        public override void OnWorldUnload() => flies.Clear();

        public override void PostUpdateEverything()
        {
            for (int i = flies.Count - 1; i >= 0; i--)
            {
                Fly f = flies[i];
                if (f.Delay > 0) f.Delay--;
                else f.Time++;

                if (f.Time >= f.Duration) { flies.RemoveAt(i); continue; }
                flies[i] = f;
            }
        }

        public override void ModifyInterfaceLayers(List<GameInterfaceLayer> layers)
        {
            int i = layers.FindIndex(l => l.Name == "Vanilla: Mouse Text");
            var layer = new LegacyGameInterfaceLayer("ExpandChest: FlyingItems", () => { Draw(Main.spriteBatch); return true; },
                                                     InterfaceScaleType.Game);
            if (i == -1) layers.Add(layer); else layers.Insert(i, layer);
        }

        private static void Draw(SpriteBatch sb)
        {
            foreach (Fly f in flies)
            {
                if (f.Delay > 0) continue;

                float t = f.Time / (float)f.Duration;
                float e = t * t * (3f - 2f * t);                       // плавный разгон/торможение
                Vector2 pos = Vector2.Lerp(f.Start, f.End, e);
                pos.Y -= (float)Math.Sin(t * Math.PI) * 36f;           // дуга вверх

                Main.instance.LoadItem(f.Type);
                Texture2D tex = TextureAssets.Item[f.Type].Value;
                Rectangle frame = Main.itemAnimations[f.Type] != null
                    ? Main.itemAnimations[f.Type].GetFrame(tex)
                    : tex.Frame();

                float scale = Math.Min(1f, 26f / Math.Max(frame.Width, frame.Height)) * MathHelper.Lerp(1f, 0.55f, t);
                float alpha = t < 0.8f ? 1f : (1f - t) / 0.2f;

                sb.Draw(tex, pos - Main.screenPosition, frame, Color.White * alpha,
                        f.Spin * f.Time, frame.Size() / 2f, scale, SpriteEffects.None, 0f);
            }
        }
    }
}
