using UnityEngine;

namespace SanguineMaps
{
    /// <summary>
    /// (owner's idea, one on every map) Token, Femtanyl's character, as on the burger cover (owner's pick of two: pale blue-grey, a big head
    /// with two tall pointed ears, eyes shut, mouth open, a drop of sweat, holding up a burger on a plate): a little figure ~37 cm tall
    /// (at scale 1.25), hidden somewhere on each map. Named "Token": the game finds it by that name and says so when you find it.
    /// </summary>
    public static class MapToken
    {
        static Vector3 V(float x, float y, float z) => new(x, y, z);
        static Vector2 V2(float x, float y) => new(x, y);

        public static GameObject Make(MapKit K, Vector3 at, float yaw, float scale = 1.25f, Color? ambient = null)
        {
            var skin = K.Plain("tokenskin", new Color(0.70f, 0.78f, 0.84f), 0.25f);
            var line = K.Plain("tokenline", new Color(0.05f, 0.06f, 0.08f), 0.1f);
            var mouth = K.Plain("tokenmouth", new Color(0.55f, 0.12f, 0.12f), 0.3f);
            var sweat = K.Plain("tokensweat", new Color(0.55f, 0.8f, 0.95f), 0.9f);
            var bun = K.Plain("tokenbun", new Color(0.78f, 0.5f, 0.22f), 0.35f);
            var patty = K.Plain("tokenpatty", new Color(0.32f, 0.14f, 0.07f), 0.2f);
            var lettuce = K.Plain("tokenlettuce", new Color(0.35f, 0.7f, 0.18f), 0.3f);
            var tomato = K.Plain("tokentomato", new Color(0.85f, 0.18f, 0.12f), 0.5f);
            var plate = K.Plain("tokenplate", new Color(0.92f, 0.92f, 0.9f), 0.6f);
            var mb = new MB(K);
            void Ell(Material m, Vector3 c, Vector3 r, int seg = 14, int rings = 9)
            {
                Vector3 P(int i, int j)
                {
                    float th = -Mathf.PI * 0.5f + Mathf.PI * i / rings, ph = 2f * Mathf.PI * j / seg;
                    return c + new Vector3(r.x * Mathf.Cos(th) * Mathf.Sin(ph), r.y * Mathf.Sin(th), r.z * Mathf.Cos(th) * Mathf.Cos(ph));
                }
                for (int i = 0; i < rings; i++)
                    for (int j = 0; j < seg; j++)
                        mb.Quad(m, P(i, j), P(i, j + 1), P(i + 1, j + 1), P(i + 1, j), V2(0, 0), V2(1, 0), V2(1, 1), V2(0, 1));
            }
            void Two(Material m, Vector3 a, Vector3 b, Vector3 c)
            {
                mb.Tri(m, a, b, c, V2(0, 0), V2(1, 0), V2(0, 1));
                mb.Tri(m, c, b, a, V2(0, 1), V2(1, 0), V2(0, 0));
            }
            // legs, body, the arm hanging down
            mb.Tube(skin, new[] { V(-0.02f, 0f, 0f), V(-0.021f, 0.05f, 0f), V(-0.018f, 0.09f, 0f) }, 0.011f, 8);
            mb.Tube(skin, new[] { V(0.02f, 0f, 0f), V(0.021f, 0.05f, 0f), V(0.018f, 0.09f, 0f) }, 0.011f, 8);
            Ell(skin, V(0f, 0.115f, 0f), V(0.026f, 0.045f, 0.022f));
            mb.Tube(skin, new[] { V(-0.03f, 0.145f, 0f), V(-0.042f, 0.11f, 0.004f), V(-0.044f, 0.08f, 0.01f) }, 0.008f, 8);
            // the head: wide and round, two tall pointed ears
            Ell(skin, V(0f, 0.215f, 0f), V(0.07f, 0.058f, 0.055f), 18, 11);
            foreach (var s in new[] { -1f, 1f })
            {
                Vector3 tip = V(s * 0.072f, 0.345f, -0.004f), b0 = V(s * 0.02f, 0.25f, 0.024f), b1 = V(s * 0.062f, 0.238f, 0.02f), b2 = V(s * 0.06f, 0.244f, -0.026f), b3 = V(s * 0.018f, 0.256f, -0.022f);
                Two(skin, b0, b1, tip); Two(skin, b1, b2, tip); Two(skin, b2, b3, tip); Two(skin, b3, b0, tip);
            }
            // the face: eyes shut (curved lines), the mouth open, a drop of sweat
            foreach (var s in new[] { -1f, 1f })
                mb.Tube(line, new[] { V(s * 0.036f, 0.226f, 0.048f), V(s * 0.024f, 0.22f, 0.054f), V(s * 0.012f, 0.223f, 0.056f) }, 0.0022f, 5);
            Ell(line, V(0f, 0.196f, 0.053f), V(0.01f, 0.009f, 0.004f), 10, 6);
            Ell(mouth, V(0f, 0.194f, 0.0555f), V(0.006f, 0.005f, 0.002f), 8, 5);
            Ell(sweat, V(-0.06f, 0.245f, 0.03f), V(0.006f, 0.009f, 0.005f), 8, 6);
            // the arm holding up the burger on its plate
            mb.Tube(skin, new[] { V(0.03f, 0.15f, 0f), V(0.055f, 0.14f, 0.025f), V(0.07f, 0.155f, 0.05f) }, 0.008f, 8);
            var pc = V(0.075f, 0.16f, 0.06f);
            mb.Cyl(plate, pc, 0.038f, 0.004f, 18, true, true);
            mb.Cyl(bun, pc + V(0, 0.004f, 0), 0.026f, 0.01f, 16, true, true);
            mb.Cyl(lettuce, pc + V(0, 0.014f, 0), 0.031f, 0.003f, 16, true, true);
            mb.Cyl(patty, pc + V(0, 0.017f, 0), 0.028f, 0.009f, 16, true, true);
            mb.Cyl(tomato, pc + V(0, 0.026f, 0), 0.025f, 0.004f, 16, true, true);
            Ell(bun, pc + V(0, 0.03f, 0), V(0.027f, 0.017f, 0.027f), 16, 8);
            var go = K.Put("Token", mb, Vector3.zero, K.Root, MapKit.Col.Box, 6f, true, ambient == null, ambient);
            go.transform.position = at;
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            go.transform.localScale = Vector3.one * scale;
            return go;
        }

    }
}