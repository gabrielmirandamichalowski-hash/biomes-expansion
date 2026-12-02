using Engine;
using Game;

namespace BiomesExpansion {
    /// <summary>
    /// Mascaras de bioma suaves (0 a 1), deterministicas pela seed do mundo.
    /// Somente leitura depois de criada, portanto segura para varias threads.
    /// </summary>
    public class BiomeNoise {
        /// <summary>
        /// MODO DE TESTE: com true, a jungle aparece em todo lugar (so para ver o bioma rapido).
        /// Em false (normal), ela surge so em regioes quentes e umidas, em manchas grandes.
        /// </summary>
        public const bool ForceJungleEverywhere = false;

        readonly TerrainContentsGenerator24 m_generator;
        readonly float m_jungleOffsetX;
        readonly float m_jungleOffsetZ;

        public BiomeNoise(TerrainContentsGenerator24 generator, int seed) {
            m_generator = generator;
            Game.Random random = new Game.Random(seed ^ 0x5EED1A);
            m_jungleOffsetX = random.Float(-5000f, 5000f);
            m_jungleOffsetZ = random.Float(-5000f, 5000f);
        }

        public static float Squish(float v, float zero, float one) => MathUtils.Saturate((v - zero) / (one - zero));

        /// <summary>Peso da jungle (0 a 1). Ver GetWeights.</summary>
        public float JungleWeight(int x, int z) {
            GetWeights(x, z, out float jungle, out _);
            return jungle;
        }

        /// <summary>Peso da jungle edge (0 a 1). Ver GetWeights.</summary>
        public float JungleEdgeWeight(int x, int z) {
            GetWeights(x, z, out _, out float edge);
            return edge;
        }

        /// <summary>
        /// Calcula de uma vez as duas mascaras (0 a 1), que dividem o mesmo ruido:
        ///  - jungle: o bioma de jungle de verdade (arvores gigantes, medias, pequenas, arbustos);
        ///  - edge (borda da jungle): faixa de transicao que circunda as jungles GRANDES, com vegetacao
        ///    mais rala e baixa (arvores pequenas, poucas medias, arbustos), sem arvores gigantes.
        /// Ingredientes (todos suaves, multiplicados):
        ///  - terreno baixo e plano (fator de cordilheira do jogo): longe de colinas e montanhas;
        ///  - clima quente e umido, calculado como o jogo mas com menos oitavas (manchas grandes);
        ///  - uma mancha de ruido proprio, de escala grande;
        ///  - nunca em deserto: exige umidade real da coluna >= 7 (o deserto do jogo e umidade < 8).
        /// A edge usa os mesmos ingredientes com limiares mais folgados (a mancha so precisa chegar a
        /// ~0,20 em vez de ~0,41), por isso ela nasce sempre ao redor das manchas de jungle e some onde
        /// a jungle de verdade comeca. Abaixo de um valor minimo as mascaras valem exatamente 0.
        /// Calibrado simulando o ruido do jogo (8 mundos): ~10,7% do mapa tem alguma jungle (~8% nucleo,
        /// manchas de ~450 blocos) e a edge cobre ~9,6% do mapa: uma faixa de ~100 a 200 blocos ao redor.
        /// </summary>
        public void GetWeights(int x, int z, out float jungle, out float edge) {
            jungle = 0f;
            edge = 0f;
            if (ForceJungleEverywhere) {
                jungle = 1f;
                return;
            }
            float scaling = m_generator.TGBiomeScaling;
            // Longe de colinas e montanhas: so em terreno baixo (a edge tolera chegar um pouco mais perto).
            float mountain = m_generator.CalculateMountainRangeFactor(x, z);
            float flatEdge = 1f - Squish(mountain, 0.80f, 0.90f);
            if (flatEdge <= 0f) {
                return;
            }
            WorldSettings settings = m_generator.m_worldSettings;
            float temperature = 16f * MathUtils.Saturate(
                3f * SimplexNoise.OctavedNoise(
                    x + m_generator.m_temperatureOffset.X,
                    z + m_generator.m_temperatureOffset.Y,
                    0.0015f / scaling,
                    2,
                    2f,
                    0.6f
                ) - 1.1f + settings.TemperatureOffset / 16f
            );
            float warmEdge = Squish(temperature, 4f, 7f);
            if (warmEdge <= 0f) {
                return;
            }
            float humidity = 16f * MathUtils.Saturate(
                3f * SimplexNoise.OctavedNoise(
                    x + m_generator.m_humidityOffset.X,
                    z + m_generator.m_humidityOffset.Y,
                    0.0012f / scaling,
                    2,
                    2f,
                    0.6f
                ) - 0.9f + settings.HumidityOffset / 16f
            );
            float wetEdge = Squish(humidity, 1f, 4f);
            if (wetEdge <= 0f) {
                return;
            }
            float patch = SimplexNoise.OctavedNoise(
                x + m_jungleOffsetX,
                z + m_jungleOffsetZ,
                0.0007f / scaling,
                2,
                2f,
                0.55f
            );
            float rawEdge = warmEdge * wetEdge * Squish(patch, 0.20f, 0.28f) * flatEdge;
            if (rawEdge <= 0.02f) {
                return;
            }
            // Deserto de verdade: o jogo gera deserto (base de arenito e areia) onde a umidade REAL
            // da coluna e menor que 8 (e temperatura maior que 8). Peso 0 se for < 7.
            float desertGate = Squish(m_generator.CalculateHumidity(x, z), 7f, 10f);
            rawEdge *= desertGate;
            // O nucleo da jungle usa os mesmos ingredientes com limiares mais exigentes
            // (sempre <= rawEdge, entao a saida antecipada acima vale para os dois).
            float rawCore = Squish(temperature, 6f, 9f)
                * Squish(humidity, 4f, 7f)
                * Squish(patch, 0.41f, 0.49f)
                * (1f - Squish(mountain, 0.76f, 0.86f))
                * desertGate;
            jungle = Squish(rawCore, 0.20f, 0.70f);
            // A edge sobe com rawEdge e some quando a jungle de verdade assume (rawCore alto).
            edge = Squish(rawEdge, 0.15f, 0.45f) * (1f - Squish(rawCore, 0.12f, 0.30f));
        }
    }
}
