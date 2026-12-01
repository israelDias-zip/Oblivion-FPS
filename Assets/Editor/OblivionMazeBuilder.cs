#if UNITY_EDITOR
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

/// <summary>
/// Oblivion - OblivionMazeBuilder v3 (script de EDITOR)
/// Gera o labirinto de terror completo (13 x 11 células de 4 m):
///  - Paredes altas (5,5 m) feitas como UMA malha só, com apenas as faces
///    visíveis. Não existem mais blocos empilhados/grudados, então acabou o
///    "pisca-pisca" de textura (z-fighting) e não há interior oco para a câmera ver.
///  - Textura das paredes alinhada ao mundo: não estica e continua de um bloco
///    para o outro.
///  - Neblina escura, luz ambiente quase nula, velas tremeluzentes, marcas de
///    arranhões e manchas nos becos, poeira no ar e névoa rasteira.
///  - Uma aparição que surge no fim dos corredores e some quando é encarada.
///  - A saída vira uma passagem de pedra com porta entreaberta e luz pálida.
///  - Minimapa circular que segue o jogador.
///  - Corrige a câmera (volta para os olhos do jogador + anti-clipping).
///
/// COMO USAR:  Oblivion > Gerar Labirinto
/// (a cena precisa já ter sido montada por "Montar Cena Completa").
/// Pode rodar de novo quantas vezes quiser: ele apaga o labirinto anterior.
///
/// MAPA (visto de cima; norte = +Z):
///   ###########E#      E saída (porta na parede do fundo)
///   #......5#...#      # parede
///   #.#######.###      S início, na sala central (2x2 com a mesa)
///   #.......#.#1#      1-5 lembranças: Negação, Raiva, Barganha,
///   #.#.#####.#.#          Depressão, Aceitação (perto -> longe)
///   #.#.#.S.....#
///   #.#.#..####.#
///   #.#4#.#3..#.#
///   #.###.###.#.#
///   #.....#2....#
///   #############
/// </summary>
public static class OblivionMazeBuilder
{
    // ── Ajustes rápidos ──────────────────────────────────────────────────
    const float Cell = 4f;          // largura do corredor (metros)
    const float WallH = 5.5f;       // altura das paredes (era 3.5 + blocos duplicados)
    static readonly bool BuildCeiling = false; // false = céu negro (some na neblina)
    // Ritmo da sanidade (0-100). Uma partida completa leva ~12-15 min.
    const float TrapDrain = 2f;          // por gatilho de caminho errado (são 8, alguns no caminho das lembranças)
    const float PassiveDrain = 0.085f;   // por segundo: ~20 min só com o tempo, na fase Negação
    const float ApparitionDrain = 3f;    // quando a aparição some depois de vista
    const int WallVariants = 3;
    const int TexSize = 512;

    // Atmosfera
    static readonly Color FogColor = new Color(0.012f, 0.013f, 0.017f);
    const float FogDensity = 0.075f;                 // ~15 m de visibilidade
    static readonly Color AmbientColor = new Color(0.045f, 0.045f, 0.055f);
    static readonly Color ExitColor = new Color(0.75f, 0.85f, 1f);

    const int Rows = 11;
    const int Cols = 13;
    const int CenterCol = 6;
    const int StartR = 5, StartC = 6;      // centro do mapa: o protagonista acorda na sala central
    const int RoomR = 6, RoomC = 6;        // célula extra aberta que transforma o centro numa sala 2x2
    const int ExitRoomR = 1, ExitC = 11;   // sala da saída; a porta fica na parede norte dela
    const string MatFolder = "Assets/Materials";
    const string GenFolder = "Assets/Generated";
    const string ScenePath = "Assets/FPS_Prototype.unity";

    // Grade de SALAS 5 x 6 (linha, coluna): cada linha liga duas salas por uma passagem.
    // Sala (i,j) vira a célula (2i+1, 2j+1); a passagem fica na célula do meio.
    static readonly int[,] Edges =
    {
        // caminho certo: início (4,2) -> saída (0,5)
        {4,2,3,2},{3,2,2,2},{2,2,2,3},{2,3,2,4},{2,4,1,4},{1,4,0,4},{0,4,0,5},
        // ramo da esquerda (longo, sem saída)
        {4,2,4,1},{4,1,4,0},{4,0,3,0},{3,0,2,0},{2,0,1,0},{1,0,0,0},{0,0,0,1},{0,1,0,2},{0,2,0,3},
        // ramo do meio-esquerda
        {1,0,1,1},{1,1,1,2},{1,2,1,3},{1,1,2,1},{2,1,3,1},
        // ramo da direita
        {2,4,2,5},{2,5,1,5},{2,5,3,5},{3,5,4,5},{4,5,4,4},{4,4,4,3},{4,4,3,4},{3,4,3,3}
    };

    // Salas (linha, coluna) que recebem WrongPathTrigger (becos e desvios errados)
    static readonly int[,] Traps =
    {
        {4,1},{0,3},{3,1},{1,3},{1,5},{4,3},{3,3},{2,5}
    };

    // Direções: 0 = norte (linha-1, +Z), 1 = sul (+1, -Z), 2 = oeste (-X), 3 = leste (+X)
    static readonly int[] DR = { -1, 1, 0, 0 };
    static readonly int[] DC = { 0, 0, -1, 1 };
    static readonly Vector3[] DV = { Vector3.forward, Vector3.back, Vector3.left, Vector3.right };

    class Mats
    {
        public Material[] wall;
        public Material floor, frame, wood, iron, glow, wax, flame, body, eyes, scratches, stain;
    }

    // ═════════════════════════════════════════════════════════════════════
    [MenuItem("Oblivion/Gerar Labirinto")]
    public static void BuildMenu()
    {
        string report;
        Build(out report);
        EditorUtility.DisplayDialog("Oblivion", report, "OK");
    }

    /// <summary>Para rodar sem abrir o editor:  Unity -batchmode -executeMethod OblivionMazeBuilder.BuildFromCommandLine</summary>
    public static void BuildFromCommandLine()
    {
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        string report;
        bool ok = Build(out report);
        Debug.Log("[OblivionMazeBuilder]\n" + report);
        EditorApplication.Exit(ok ? 0 : 1);
    }

    [MenuItem("Oblivion/Regenerar Texturas Sujas")]
    public static void RegenerateTextures()
    {
        GetWallMaterials(true);
        GetFloorMaterial(true);
        Debug.Log("[Oblivion] Texturas sujas regeneradas em " + MatFolder);
    }

    static bool Build(out string report)
    {
        var sb = new StringBuilder();
        var player = GameObject.Find("Player");
        if (player == null)
        {
            report = "Não achei o Player. Rode primeiro: Oblivion > Montar Cena Completa.";
            return false;
        }

        // Limpa versões anteriores
        DestroyIfExists("Greybox");
        DestroyIfExists("Maze");
        DestroyIfExists("MazeExit");
        DestroyIfExists("Apparition");
        DestroyIfExists("Ambience");
        DestroyIfExists("Story");
        EnsureFolder(GenFolder);

        var rng = new System.Random(7);
        char[,] map = BuildMap();
        Mats mats = BuildMaterials();
        var root = new GameObject("Maze").transform;

        BuildWallsAndFloor(map, mats, root);
        sb.AppendLine("• Paredes de " + WallH + " m numa malha única (sem blocos empilhados)");

        SpookyDoor exitDoor;
        MazeExit exit = BuildDoorway(mats, root, out exitDoor);
        sb.AppendLine("• Saída: passagem de pedra com porta trancada e luz pálida vazando");

        BuildTraps(root);
        BuildProps(map, mats, root, rng, sb);
        SetupAtmosphere(player, sb);
        FixCamera(player, sb);

        new GameObject("Ambience").AddComponent<ProceduralAmbience>();
        sb.AppendLine("• Som ambiente procedural (drone, goteiras, rangidos, sussurros, coração)");

        BuildApparition(map, mats, sb);
        BuildHudExtras(player, map, exit, sb);
        BuildCentralRoom(mats, root, sb);
        BuildStory(map, mats, root, sb);
        BuildAltar(mats, root, exitDoor, sb);
        BuildThreshold(root, exitDoor, exit, sb);

        // Player acorda na sala central, olhando para a mesa com as duas cadeiras
        player.transform.position = CellPos(StartR, StartC) + new Vector3(0f, 0.1f, 0f);
        player.transform.rotation = Quaternion.Euler(0f, 180f, 0f);

        var scene = EditorSceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();

        Selection.activeGameObject = root.gameObject;
        sb.AppendLine();
        sb.AppendLine("Cena salva! Aperte Play e clique em INICIAR.");
        report = sb.ToString();
        return true;
    }

    // ═════════════════════════════════════════════════════════════════════
    //  Mapa
    // ═════════════════════════════════════════════════════════════════════
    static char[,] BuildMap()
    {
        var m = new char[Rows, Cols];
        for (int r = 0; r < Rows; r++)
            for (int c = 0; c < Cols; c++)
                m[r, c] = '#';
        for (int i = 0; i < 5; i++)
            for (int j = 0; j < 6; j++)
                m[2 * i + 1, 2 * j + 1] = '.';
        for (int e = 0; e < Edges.GetLength(0); e++)
            m[Edges[e, 0] + Edges[e, 2] + 1, Edges[e, 1] + Edges[e, 3] + 1] = '.';
        m[ExitRoomR - 1, ExitC] = 'E'; // nicho atrás da porta
        m[RoomR, RoomC] = '.';         // sala central (junto com 5,5 / 5,6 / 6,5)
        return m;
    }

    static bool IsOpen(char[,] m, int r, int c)
    {
        return r >= 0 && r < Rows && c >= 0 && c < Cols && m[r, c] != '#';
    }

    static int OpenNeighbors(char[,] m, int r, int c)
    {
        int n = 0;
        for (int d = 0; d < 4; d++) if (IsOpen(m, r + DR[d], c + DC[d])) n++;
        return n;
    }

    static Vector3 CellPos(int r, int c)
    {
        return new Vector3((c - CenterCol) * Cell, 0f, (Rows - 1 - r) * Cell);
    }

    static int Variant(int r, int c)
    {
        int h = (r * 73856093) ^ (c * 19349663);
        return (h & 0x7fffffff) % WallVariants;
    }

    // ═════════════════════════════════════════════════════════════════════
    //  Geometria
    // ═════════════════════════════════════════════════════════════════════
    class MeshBuilder
    {
        readonly List<Vector3> verts = new List<Vector3>();
        readonly List<Vector2> uvs = new List<Vector2>();
        readonly List<int>[] tris;

        public MeshBuilder(int subMeshes)
        {
            tris = new List<int>[subMeshes];
            for (int i = 0; i < subMeshes; i++) tris[i] = new List<int>();
        }

        /// <summary>
        /// Quadrado virado para "normal". UV em metros do mundo (u ao longo da face,
        /// v na direção upDir dividido por vScale), então a textura nunca estica.
        /// </summary>
        public void Face(int sub, Vector3 center, Vector3 normal, Vector3 upDir, float w, float h, float vScale)
        {
            Vector3 right = Vector3.Cross(upDir, -normal).normalized;
            Vector3 p0 = center - right * (w / 2f) - upDir * (h / 2f);
            Vector3 p1 = p0 + upDir * h;
            Vector3 p2 = p1 + right * w;
            Vector3 p3 = p0 + right * w;

            int i = verts.Count;
            foreach (var p in new[] { p0, p1, p2, p3 })
            {
                verts.Add(p);
                uvs.Add(new Vector2(Vector3.Dot(p, right) / Cell, Vector3.Dot(p, upDir) / vScale));
            }
            tris[sub].AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
        }

        public void Box(int sub, Vector3 center, Vector3 size)
        {
            Vector3 hx = Vector3.right * size.x / 2f, hy = Vector3.up * size.y / 2f, hz = Vector3.forward * size.z / 2f;
            Face(sub, center + hx, Vector3.right,   Vector3.up, size.z, size.y, WallH);
            Face(sub, center - hx, Vector3.left,    Vector3.up, size.z, size.y, WallH);
            Face(sub, center + hz, Vector3.forward, Vector3.up, size.x, size.y, WallH);
            Face(sub, center - hz, Vector3.back,    Vector3.up, size.x, size.y, WallH);
            Face(sub, center + hy, Vector3.up,      Vector3.forward, size.x, size.z, Cell);
            Face(sub, center - hy, Vector3.down,    Vector3.forward, size.x, size.z, Cell);
        }

        public Mesh ToMesh(string name)
        {
            var mesh = new Mesh { name = name };
            if (verts.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = tris.Length;
            for (int i = 0; i < tris.Length; i++) mesh.SetTriangles(tris[i], i);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents(); // necessário para o normal map
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    static void BuildWallsAndFloor(char[,] map, Mats mats, Transform root)
    {
        var walls = new MeshBuilder(WallVariants);
        var floor = new MeshBuilder(1);

        for (int r = 0; r < Rows; r++)
        {
            for (int c = 0; c < Cols; c++)
            {
                if (!IsOpen(map, r, c)) continue;
                Vector3 cc = CellPos(r, c);

                floor.Face(0, cc, Vector3.up, Vector3.forward, Cell, Cell, Cell);
                if (BuildCeiling)
                    floor.Face(0, cc + Vector3.up * WallH, Vector3.down, Vector3.forward, Cell, Cell, Cell);

                for (int d = 0; d < 4; d++)
                {
                    int nr = r + DR[d], nc = c + DC[d];
                    if (IsOpen(map, nr, nc)) continue;
                    if (r == ExitRoomR && c == ExitC && d == 0) continue; // vão da porta

                    Vector3 fc = cc + DV[d] * (Cell / 2f) + Vector3.up * (WallH / 2f);
                    walls.Face(Variant(nr, nc), fc, -DV[d], Vector3.up, Cell, WallH, WallH);
                }
            }
        }

        MakeMeshObject("Walls", root, SaveMesh(walls.ToMesh("Maze_Walls"), "Maze_Walls"), mats.wall, true);
        MakeMeshObject("Floor", root, SaveMesh(floor.ToMesh("Maze_Floor"), "Maze_Floor"), new[] { mats.floor }, true);
    }

    static GameObject MakeMeshObject(string name, Transform parent, Mesh mesh, Material[] materials, bool collider)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterials = materials;
        if (collider) go.AddComponent<MeshCollider>().sharedMesh = mesh;
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
        return go;
    }

    static Mesh SaveMesh(Mesh mesh, string fileName)
    {
        string path = GenFolder + "/" + fileName + ".asset";
        if (AssetDatabase.LoadAssetAtPath<Mesh>(path) != null) AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(mesh, path);
        return mesh;
    }

    // ═════════════════════════════════════════════════════════════════════
    //  Saída: passagem de pedra + porta entreaberta + luz do outro lado
    // ═════════════════════════════════════════════════════════════════════
    static MazeExit BuildDoorway(Mats mats, Transform root, out SpookyDoor exitDoor)
    {
        Vector3 room = CellPos(ExitRoomR, ExitC);
        Vector3 alcove = CellPos(ExitRoomR - 1, ExitC);
        float zb = room.z + Cell / 2f;          // linha da parede norte da sala
        float x0 = room.x - Cell / 2f, x1 = room.x + Cell / 2f;
        const float doorW = 2.2f, doorH = 3f, depth = 0.5f;
        float dl = room.x - doorW / 2f, dr = room.x + doorW / 2f;
        float zc = zb + depth / 2f;

        var mb = new MeshBuilder(2);
        // Parede com o vão da porta
        mb.Box(0, new Vector3((x0 + dl) / 2f, WallH / 2f, zc), new Vector3(dl - x0, WallH, depth));
        mb.Box(0, new Vector3((dr + x1) / 2f, WallH / 2f, zc), new Vector3(x1 - dr, WallH, depth));
        mb.Box(0, new Vector3(room.x, (doorH + WallH) / 2f, zc), new Vector3(doorW, WallH - doorH, depth));
        // Batente de pedra (colunas, verga, pedra-chave e soleira)
        mb.Box(1, new Vector3(dl - 0.2f, 1.65f, zb - 0.15f), new Vector3(0.4f, 3.3f, 0.3f));
        mb.Box(1, new Vector3(dr + 0.2f, 1.65f, zb - 0.15f), new Vector3(0.4f, 3.3f, 0.3f));
        mb.Box(1, new Vector3(room.x, doorH + 0.25f, zb - 0.15f), new Vector3(doorW + 1.2f, 0.5f, 0.4f));
        mb.Box(1, new Vector3(room.x, doorH + 0.65f, zb - 0.17f), new Vector3(0.5f, 0.35f, 0.45f));
        mb.Box(1, new Vector3(room.x, 0.04f, zc), new Vector3(doorW, 0.08f, depth + 0.4f));
        MakeMeshObject("Doorway", root, SaveMesh(mb.ToMesh("Maze_Doorway"), "Maze_Doorway"),
            new[] { mats.wall[0], mats.frame }, true);

        // Porta velha, presa na dobradiça da direita. Começa TRANCADA: só o altar abre.
        var exitDoorGO = new GameObject("ExitDoor");
        exitDoorGO.transform.SetParent(root, false);
        exitDoorGO.transform.position = new Vector3(room.x, 0f, zc);
        exitDoorGO.transform.rotation = Quaternion.LookRotation(Vector3.forward); // para dentro do nicho
        var pivot = new GameObject("DoorPivot").transform;
        pivot.SetParent(exitDoorGO.transform, false);
        pivot.position = new Vector3(dr, 0f, zc);
        var dm = new MeshBuilder(2);
        dm.Box(0, new Vector3(-doorW / 2f, doorH / 2f, 0f), new Vector3(doorW - 0.05f, doorH - 0.05f, 0.1f));
        dm.Box(1, new Vector3(-doorW / 2f, 0.6f, 0f), new Vector3(doorW - 0.02f, 0.08f, 0.13f));
        dm.Box(1, new Vector3(-doorW / 2f, doorH - 0.6f, 0f), new Vector3(doorW - 0.02f, 0.08f, 0.13f));
        dm.Box(1, new Vector3(-doorW + 0.25f, 1.4f, -0.08f), new Vector3(0.06f, 0.2f, 0.06f)); // puxador
        var door = MakeMeshObject("Door", pivot, SaveMesh(dm.ToMesh("Maze_Door"), "Maze_Door"),
            new[] { mats.wood, mats.iron }, false);
        GameObjectUtility.SetStaticEditorFlags(door, 0);
        var dcol = door.AddComponent<BoxCollider>();
        dcol.center = new Vector3(-doorW / 2f, doorH / 2f, 0f);
        dcol.size = new Vector3(doorW, doorH, 0.12f);
        pivot.localRotation = Quaternion.identity; // fechada
        exitDoor = exitDoorGO.AddComponent<SpookyDoor>();
        exitDoor.Setup(pivot, false, true);
        Set(exitDoor, "openAngle", 75f);
        Set(exitDoor, "openSeconds", 2.4f);
        Set(exitDoor, "lockedThought", "Não abre. Falta alguma coisa... falta eu lembrar.");

        // "Luz do outro lado": painel brilhante no fundo do nicho
        var glow = GameObject.CreatePrimitive(PrimitiveType.Quad);
        glow.name = "ExitGlow";
        Object.DestroyImmediate(glow.GetComponent<Collider>());
        glow.transform.SetParent(root, false);
        glow.transform.position = new Vector3(alcove.x, WallH / 2f, alcove.z + Cell / 2f - 0.03f);
        glow.transform.localScale = new Vector3(Cell - 0.1f, WallH, 1f);
        glow.GetComponent<Renderer>().sharedMaterial = mats.glow;

        // Trigger da vitória (dentro do nicho, depois da porta)
        var exitGO = new GameObject("MazeExit");
        exitGO.transform.position = new Vector3(alcove.x, 1.5f, alcove.z + 0.4f);
        var box = exitGO.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = new Vector3(Cell - 0.4f, 3f, Cell - 1.2f);
        var exit = exitGO.AddComponent<MazeExit>();

        var lightGO = new GameObject("ExitLight");
        lightGO.transform.SetParent(exitGO.transform, false);
        lightGO.transform.position = new Vector3(alcove.x, 2.4f, alcove.z + 0.6f);
        var l = lightGO.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = ExitColor;
        l.intensity = 2.2f;
        l.range = 13f;
        l.shadows = LightShadows.Soft;
        l.shadowStrength = 0.9f;

        MakeParticles("ExitDust", exitGO.transform, new Vector3(0f, 0.3f, -0.4f), new Vector3(3.5f, 3.5f, 3f),
            18f, new Vector2(5f, 8f), new Vector2(0.015f, 0.04f), new Color(0.85f, 0.9f, 1f, 0.7f), 0.05f, 200, 0.08f);

        Set(exit, "exitLight", l);
        Set(exit, "exitColor", ExitColor);
        Set(exit, "glowRenderers", new Renderer[] { glow.GetComponent<Renderer>() });
        Set(exit, "door", null); // quem mexe na porta agora é o SpookyDoor (trancada até o altar)
        return exit;
    }

    /// <summary>Decisão final, no vão da porta da saída: seguir em frente ou olhar para trás.</summary>
    static void BuildThreshold(Transform root, SpookyDoor exitDoor, MazeExit exit, StringBuilder sb)
    {
        var go = new GameObject("FinalChoice");
        go.transform.SetParent(root, false);
        go.transform.position = CellPos(ExitRoomR, ExitC) + Vector3.forward * (Cell / 2f - 0.7f) + Vector3.up * 1.5f;
        var box = go.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = new Vector3(2.4f, 3f, 1.4f);
        var fc = go.AddComponent<FinalChoice>();
        fc.Setup(exitDoor, exit);
        EditorUtility.SetDirty(fc);
        sb.AppendLine("• Decisão final na porta: seguir em frente ou olhar para trás (3 finais)");
    }

    // ═════════════════════════════════════════════════════════════════════
    //  Puzzle: altar das cinco velas na sala da saída
    // ═════════════════════════════════════════════════════════════════════
    static void BuildAltar(Mats mats, Transform root, SpookyDoor exitDoor, StringBuilder sb)
    {
        Vector3 room = CellPos(ExitRoomR, ExitC);
        var altarGO = new GameObject("Altar");
        altarGO.transform.SetParent(root, false);
        // encostado na parede sul da sala, virado para a porta
        altarGO.transform.position = room + Vector3.back * (Cell / 2f - 0.45f);
        altarGO.transform.rotation = Quaternion.LookRotation(Vector3.forward);
        var t = altarGO.transform;

        var slab = Prim(PrimitiveType.Cube, "Slab", t, new Vector3(0f, 0.5f, 0f), new Vector3(2.8f, 1f, 0.6f), mats.frame);
        slab.AddComponent<BoxCollider>();
        Prim(PrimitiveType.Cube, "Top", t, new Vector3(0f, 1.03f, 0f), new Vector3(3f, 0.06f, 0.7f), mats.frame);
        AddDecal(t, ExitRoomR, ExitC, 1, mats.stain, 2.2f, 1.6f); // mancha na parede acima

        // velas em ordem embaralhada (fixa), para a posição não entregar a resposta
        int[] order = { 3, 0, 4, 1, 2 };
        var candles = new AltarCandle[StoryData.StageCount];
        // área da sala: dispara a inscrição e a pressão extra na sanidade.
        // Precisa existir ANTES do AltarPuzzle (RequireComponent criaria um colisor sólido).
        var zone = altarGO.AddComponent<BoxCollider>();
        zone.isTrigger = true;
        zone.center = new Vector3(0f, 1.5f, Cell / 2f - 0.45f);
        zone.size = new Vector3(Cell * 0.95f, 3f, Cell * 0.95f);
        var puzzle = altarGO.AddComponent<AltarPuzzle>();
        for (int i = 0; i < order.Length; i++)
        {
            int stage = order[i];
            var holder = new GameObject("Candle_" + StoryData.StageNames[stage]).transform;
            holder.SetParent(t, false);
            holder.localPosition = new Vector3(-1.1f + i * 0.55f, 1.06f, 0f);
            float h = 0.16f + 0.05f * ((i * 7) % 3);
            Prim(PrimitiveType.Cylinder, "Wax", holder, new Vector3(0f, h, 0f), new Vector3(0.08f, h, 0.08f), mats.wax);
            var flame = Prim(PrimitiveType.Sphere, "Flame", holder, new Vector3(0f, h * 2f + 0.05f, 0f), new Vector3(0.045f, 0.09f, 0.045f), mats.flame);
            flame.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;

            var lgo = new GameObject("CandleLight");
            lgo.transform.SetParent(holder, false);
            lgo.transform.localPosition = new Vector3(0f, h * 2f + 0.15f, 0.15f);
            var l = lgo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(1f, 0.55f, 0.25f);
            l.intensity = 0.9f;
            l.range = 4f;
            l.shadows = LightShadows.None;
            var fl = lgo.AddComponent<FlickerLight>();
            Set(fl, "flameRenderer", flame.transform);
            Set(fl, "baseIntensity", 0.9f);

            var col = holder.gameObject.AddComponent<BoxCollider>();
            col.isTrigger = true;
            col.center = new Vector3(0f, 0.2f, 0f);
            col.size = new Vector3(0.4f, 0.6f, 0.5f);

            var ac = holder.gameObject.AddComponent<AltarCandle>();
            ac.Setup(stage, puzzle, flame, l);
            EditorUtility.SetDirty(ac);
            candles[i] = ac;
        }

        puzzle.Setup(candles, exitDoor);
        EditorUtility.SetDirty(puzzle);
        sb.AppendLine("• Altar das cinco velas: acender na ordem do luto destranca a saída");
    }

    // ═════════════════════════════════════════════════════════════════════
    //  Gatilhos, adereços e aparição
    // ═════════════════════════════════════════════════════════════════════
    static void BuildTraps(Transform root)
    {
        for (int t = 0; t < Traps.GetLength(0); t++)
        {
            int ri = Traps[t, 0], ci = Traps[t, 1];
            var go = new GameObject("WrongPath_" + ri + "_" + ci);
            go.transform.SetParent(root);
            go.transform.position = CellPos(2 * ri + 1, 2 * ci + 1) + Vector3.up * 1.2f;
            var box = go.AddComponent<BoxCollider>();
            box.size = new Vector3(Cell * 0.8f, 2.4f, Cell * 0.8f);
            box.isTrigger = true;
            var trig = go.AddComponent<WrongPathTrigger>();
            Set(trig, "sanityDrainAmount", TrapDrain);
        }
    }

    static void BuildProps(char[,] map, Mats mats, Transform root, System.Random rng, StringBuilder sb)
    {
        var props = new GameObject("Props").transform;
        props.SetParent(root, false);

        var deadEnds = new List<Vector2Int>();
        var junctions = new List<Vector2Int>();
        for (int r = 0; r < Rows; r++)
            for (int c = 0; c < Cols; c++)
            {
                if (map[r, c] != '.' || (r == StartR && c == StartC)) continue;
                int n = OpenNeighbors(map, r, c);
                if (n == 1) deadEnds.Add(new Vector2Int(r, c));
                else if (n >= 3) junctions.Add(new Vector2Int(r, c));
            }

        // ── Marcas nos becos: arranhões (alguém contou os dias) e manchas ──
        int decals = 0;
        foreach (var de in deadEnds)
        {
            int open = -1;
            for (int d = 0; d < 4; d++) if (IsOpen(map, de.x + DR[d], de.y + DC[d])) open = d;
            int wallDir = open ^ 1; // parede de frente para quem chega
            bool scratch = decals % 2 == 0;
            AddDecal(props, de.x, de.y, wallDir, scratch ? mats.scratches : mats.stain,
                scratch ? 1.5f : 1.25f, scratch ? 1.4f : 2.1f);
            decals++;
        }
        // Alguns arranhões soltos pelos corredores (nunca na mesma face de outro decalque)
        var usedFaces = new HashSet<int>();
        for (int k = 0, tries = 0; k < 5 && tries < 200; tries++)
        {
            int r = 1 + rng.Next(Rows - 2), c = 1 + rng.Next(Cols - 2);
            if (map[r, c] != '.' || OpenNeighbors(map, r, c) == 1) continue;
            for (int d = 0; d < 4; d++)
            {
                int key = (r * Cols + c) * 4 + d;
                if (IsOpen(map, r + DR[d], c + DC[d]) || usedFaces.Contains(key)) continue;
                usedFaces.Add(key);
                AddDecal(props, r, c, d, mats.scratches, 0.9f + (float)rng.NextDouble(), 0.9f);
                decals++;
                k++;
                break;
            }
        }

        // ── Velas nas paredes: uma (quase apagando) no início e o resto nas bifurcações ──
        int candles = 0;
        AddCandle(props, map, StartR, StartC, mats, rng, true);
        candles++;
        Shuffle(junctions, rng);
        foreach (var j in junctions)
        {
            if (candles >= 8) break;
            AddCandle(props, map, j.x, j.y, mats, rng, rng.NextDouble() < 0.3);
            candles++;
        }

        sb.AppendLine("• " + candles + " velas tremeluzentes e " + decals + " marcas nas paredes");
    }

    static void AddDecal(Transform parent, int r, int c, int wallDir, Material mat, float y, float size)
    {
        var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
        q.name = "Decal_" + mat.name;
        Object.DestroyImmediate(q.GetComponent<Collider>());
        q.transform.SetParent(parent, false);
        q.transform.position = CellPos(r, c) + DV[wallDir] * (Cell / 2f - 0.02f) + Vector3.up * y;
        q.transform.rotation = Quaternion.LookRotation(DV[wallDir]); // a face visível olha para o corredor
        q.transform.localScale = new Vector3(size, size, 1f);
        var rend = q.GetComponent<Renderer>();
        rend.sharedMaterial = mat;
        rend.shadowCastingMode = ShadowCastingMode.Off;
    }

    static void AddCandle(Transform parent, char[,] map, int r, int c, Mats mats, System.Random rng, bool dying)
    {
        var walls = new List<int>();
        for (int d = 0; d < 4; d++) if (!IsOpen(map, r + DR[d], c + DC[d])) walls.Add(d);
        if (walls.Count == 0) return;
        int w = walls[rng.Next(walls.Count)];

        var holder = new GameObject("Candle_" + r + "_" + c).transform;
        holder.SetParent(parent, false);
        holder.position = CellPos(r, c) + DV[w] * (Cell / 2f) + Vector3.up * 2f;
        holder.rotation = Quaternion.LookRotation(-DV[w]); // +Z aponta para o corredor

        Prim(PrimitiveType.Cube, "Bracket", holder, new Vector3(0f, 0f, 0.15f), new Vector3(0.08f, 0.06f, 0.3f), mats.iron);
        Prim(PrimitiveType.Cube, "Plate", holder, new Vector3(0f, 0.03f, 0.3f), new Vector3(0.2f, 0.025f, 0.2f), mats.iron);
        Prim(PrimitiveType.Cylinder, "Wax", holder, new Vector3(0f, 0.15f, 0.3f), new Vector3(0.07f, 0.11f, 0.07f), mats.wax);
        var flame = Prim(PrimitiveType.Sphere, "Flame", holder, new Vector3(0f, 0.31f, 0.3f), new Vector3(0.04f, 0.08f, 0.04f), mats.flame);
        flame.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;

        var lgo = new GameObject("CandleLight");
        lgo.transform.SetParent(holder, false);
        lgo.transform.localPosition = new Vector3(0f, 0.38f, 0.45f);
        var l = lgo.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = new Color(1f, 0.55f, 0.25f);
        l.intensity = dying ? 0.8f : 1.15f;
        l.range = 5.5f;
        l.shadows = LightShadows.None;
        var fl = lgo.AddComponent<FlickerLight>();
        Set(fl, "flameRenderer", flame.transform);
        Set(fl, "dropoutsPerSecond", dying ? 0.7f : 0.12f);
        Set(fl, "flickerAmount", dying ? 0.45f : 0.25f);
    }

    static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        return go;
    }

    static void BuildApparition(char[,] map, Mats mats, StringBuilder sb)
    {
        var spots = new List<Vector3>();
        for (int r = 0; r < Rows; r++)
            for (int c = 0; c < Cols; c++)
            {
                if (map[r, c] != '.' || OpenNeighbors(map, r, c) != 1) continue;
                if (Mathf.Abs(r - StartR) + Mathf.Abs(c - StartC) < 4) continue;
                spots.Add(CellPos(r, c));
            }

        var root = new GameObject("Apparition");
        var t = root.transform;
        Prim(PrimitiveType.Capsule, "Body", t, new Vector3(0f, 1.05f, 0f), new Vector3(0.42f, 1.05f, 0.3f), mats.body);
        Prim(PrimitiveType.Sphere, "Head", t, new Vector3(0f, 2.2f, 0.02f), new Vector3(0.28f, 0.36f, 0.3f), mats.body);
        Prim(PrimitiveType.Capsule, "ArmL", t, new Vector3(-0.27f, 1.2f, 0f), new Vector3(0.09f, 0.6f, 0.09f), mats.body);
        Prim(PrimitiveType.Capsule, "ArmR", t, new Vector3(0.27f, 1.2f, 0f), new Vector3(0.09f, 0.6f, 0.09f), mats.body);
        Prim(PrimitiveType.Sphere, "EyeL", t, new Vector3(-0.06f, 2.24f, 0.14f), Vector3.one * 0.035f, mats.eyes);
        Prim(PrimitiveType.Sphere, "EyeR", t, new Vector3(0.06f, 2.24f, 0.14f), Vector3.one * 0.035f, mats.eyes);

        var app = root.AddComponent<Apparition>();
        app.SetSpots(spots.ToArray());
        Set(app, "sanityDrain", ApparitionDrain);
        EditorUtility.SetDirty(app);
        sb.AppendLine("• Aparição: " + spots.Count + " pontos possíveis nos becos");
    }

    // ═════════════════════════════════════════════════════════════════════
    //  História: sala central e fragmentos de memória
    // ═════════════════════════════════════════════════════════════════════
    /// <summary>Mesa posta para dois, uma cadeira caída. É a primeira coisa que o jogador vê.</summary>
    static void BuildCentralRoom(Mats mats, Transform root, StringBuilder sb)
    {
        var room = new GameObject("CentralRoom").transform;
        room.SetParent(root, false);
        room.position = CellPos(RoomR, RoomC) + new Vector3(-0.4f, 0f, 0.6f);

        // Mesa
        var table = new GameObject("Table").transform;
        table.SetParent(room, false);
        Prim(PrimitiveType.Cube, "Top", table, new Vector3(0f, 0.78f, 0f), new Vector3(1.3f, 0.06f, 0.85f), mats.wood);
        foreach (var lx in new[] { -0.58f, 0.58f })
            foreach (var lz in new[] { -0.36f, 0.36f })
                Prim(PrimitiveType.Cube, "Leg", table, new Vector3(lx, 0.38f, lz), new Vector3(0.06f, 0.76f, 0.06f), mats.wood);
        var tcol = table.gameObject.AddComponent<BoxCollider>();
        tcol.center = new Vector3(0f, 0.4f, 0f);
        tcol.size = new Vector3(1.3f, 0.8f, 0.85f);

        // Duas xícaras: uma ainda cheia, a outra nunca usada
        Prim(PrimitiveType.Cylinder, "CupA", table, new Vector3(-0.3f, 0.85f, -0.15f), new Vector3(0.09f, 0.05f, 0.09f), mats.wax);
        Prim(PrimitiveType.Cylinder, "CupB", table, new Vector3(0.3f, 0.85f, 0.12f), new Vector3(0.09f, 0.05f, 0.09f), mats.wax);

        // Cadeira do protagonista (em pé) e a outra caída no chão
        MakeChair(room, mats, new Vector3(0f, 0f, -0.75f), Quaternion.identity);
        MakeChair(room, mats, new Vector3(0.35f, 0.22f, 1.05f), Quaternion.Euler(-80f, 160f, 8f));

        sb.AppendLine("• Sala central: mesa posta para dois e uma cadeira caída");
    }

    static void MakeChair(Transform parent, Mats mats, Vector3 pos, Quaternion rot)
    {
        var chair = new GameObject("Chair").transform;
        chair.SetParent(parent, false);
        chair.localPosition = pos;
        chair.localRotation = rot;
        Prim(PrimitiveType.Cube, "Seat", chair, new Vector3(0f, 0.46f, 0f), new Vector3(0.45f, 0.05f, 0.45f), mats.wood);
        Prim(PrimitiveType.Cube, "Back", chair, new Vector3(0f, 0.75f, -0.2f), new Vector3(0.45f, 0.55f, 0.05f), mats.wood);
        foreach (var lx in new[] { -0.19f, 0.19f })
            foreach (var lz in new[] { -0.19f, 0.19f })
                Prim(PrimitiveType.Cube, "Leg", chair, new Vector3(lx, 0.22f, lz), new Vector3(0.04f, 0.44f, 0.04f), mats.wood);
    }

    /// <summary>
    /// Cria o StoryManager e espalha as 5 lembranças pelos becos, da mais
    /// perto do centro (Negação) até a mais longe (Aceitação).
    /// </summary>
    static void BuildStory(char[,] map, Mats mats, Transform root, StringBuilder sb)
    {
        // O valor salvo na cena tem prioridade sobre o do código: grava aqui.
        var sanity = Object.FindObjectOfType<SanitySystem>();
        if (sanity != null) Set(sanity, "passiveDrainPerSecond", PassiveDrain);

        var story = new GameObject("Story");
        story.AddComponent<StoryManager>();
        story.AddComponent<JumpscareDirector>();
        story.AddComponent<StageDirector>();

        // Distância a pé (BFS) a partir do início
        var dist = new int[Rows, Cols];
        for (int r = 0; r < Rows; r++) for (int c = 0; c < Cols; c++) dist[r, c] = -1;
        var q = new Queue<Vector2Int>();
        dist[StartR, StartC] = 0;
        q.Enqueue(new Vector2Int(StartR, StartC));
        while (q.Count > 0)
        {
            var p = q.Dequeue();
            for (int d = 0; d < 4; d++)
            {
                int nr = p.x + DR[d], nc = p.y + DC[d];
                if (!IsOpen(map, nr, nc) || map[nr, nc] == 'E' || dist[nr, nc] >= 0) continue;
                dist[nr, nc] = dist[p.x, p.y] + 1;
                q.Enqueue(new Vector2Int(nr, nc));
            }
        }

        var deadEnds = new List<Vector2Int>();
        for (int r = 0; r < Rows; r++)
            for (int c = 0; c < Cols; c++)
                if (map[r, c] == '.' && dist[r, c] >= 3 && OpenNeighbors(map, r, c) == 1)
                    deadEnds.Add(new Vector2Int(r, c));
        deadEnds.Sort((a, b) => dist[a.x, a.y].CompareTo(dist[b.x, b.y]));

        // Escolhe 5 espalhados ao longo da lista (perto -> longe)
        var chosen = new List<Vector2Int>();
        int n = Mathf.Min(StoryData.StageCount, deadEnds.Count);
        for (int i = 0; i < n; i++)
        {
            int idx = n == 1 ? deadEnds.Count - 1 : Mathf.RoundToInt(i * (deadEnds.Count - 1) / (float)(n - 1));
            if (!chosen.Contains(deadEnds[idx])) chosen.Add(deadEnds[idx]);
        }

        var parent = new GameObject("Memories").transform;
        parent.SetParent(root, false);
        for (int i = 0; i < chosen.Count; i++)
            MakeFragment(parent, map, chosen[i], i, mats);

        sb.AppendLine("• " + chosen.Count + " lembranças (estágios do luto) espalhadas pelos becos");
        if (chosen.Count < StoryData.StageCount)
            sb.AppendLine("  ⚠ Só havia " + deadEnds.Count + " becos: faltam lembranças!");

        BuildDoorsAndScares(map, chosen, mats, root, sb);
    }

    // Estágios cuja porta esconde um susto (Raiva e Depressão)
    static readonly int[] ScareDoorStages = { 1, 3 };
    // Células com eventos de terror ao entrar
    static readonly int[,] ScareZones = { { 1, 3, (int)ScareZone.Kind.BehindYou }, { 9, 9, (int)ScareZone.Kind.Blackout } };
    const float DoorW = 1.6f, DoorH = 2.6f, FrameT = 0.3f;

    /// <summary>
    /// Uma porta na entrada de cada beco com lembrança (vira uma "sala") e
    /// zonas que disparam sustos quando o jogador passa.
    /// </summary>
    static void BuildDoorsAndScares(char[,] map, List<Vector2Int> rooms, Mats mats, Transform root, StringBuilder sb)
    {
        var doorsRoot = new GameObject("Doors").transform;
        doorsRoot.SetParent(root, false);
        var frames = new MeshBuilder(1);
        int scares = 0;

        for (int i = 0; i < rooms.Count; i++)
        {
            var cell = rooms[i];
            int open = 0;
            for (int d = 0; d < 4; d++) if (IsOpen(map, cell.x + DR[d], cell.y + DC[d])) open = d;
            Vector3 a = CellPos(cell.x, cell.y), b = CellPos(cell.x + DR[open], cell.y + DC[open]);
            Vector3 center = (a + b) / 2f;
            Vector3 fwd = -DV[open];                       // do corredor para dentro da sala
            Vector3 right = Vector3.Cross(Vector3.up, fwd); // ao longo do batente

            // Batente: duas paredes laterais + verga sobre o vão
            float side = (Cell - DoorW) / 2f;
            Vector3 sideSize = Abs(right * side + Vector3.up * WallH + fwd * FrameT);
            frames.Box(0, center + right * (DoorW / 2f + side / 2f) + Vector3.up * (WallH / 2f), sideSize);
            frames.Box(0, center - right * (DoorW / 2f + side / 2f) + Vector3.up * (WallH / 2f), sideSize);
            frames.Box(0, center + Vector3.up * ((DoorH + WallH) / 2f), Abs(right * DoorW + Vector3.up * (WallH - DoorH) + fwd * FrameT));

            var door = new GameObject("Door_" + StoryData.StageNames[i]);
            door.transform.SetParent(doorsRoot, false);
            door.transform.position = center;
            door.transform.rotation = Quaternion.LookRotation(fwd);

            var pivot = new GameObject("Pivot").transform;
            pivot.SetParent(door.transform, false);
            pivot.localPosition = new Vector3(DoorW / 2f, 0f, 0f);
            var leaf = Prim(PrimitiveType.Cube, "Leaf", pivot, new Vector3(-DoorW / 2f, DoorH / 2f, 0f),
                new Vector3(DoorW - 0.04f, DoorH - 0.04f, 0.08f), mats.wood);
            leaf.AddComponent<BoxCollider>();
            Prim(PrimitiveType.Cube, "Band", pivot, new Vector3(-DoorW / 2f, 0.5f, 0f), new Vector3(DoorW - 0.02f, 0.07f, 0.1f), mats.iron);
            Prim(PrimitiveType.Cube, "Band", pivot, new Vector3(-DoorW / 2f, DoorH - 0.5f, 0f), new Vector3(DoorW - 0.02f, 0.07f, 0.1f), mats.iron);
            Prim(PrimitiveType.Sphere, "Knob", pivot, new Vector3(-DoorW + 0.18f, 1.1f, -0.07f), Vector3.one * 0.07f, mats.iron);
            Prim(PrimitiveType.Sphere, "Knob", pivot, new Vector3(-DoorW + 0.18f, 1.1f, 0.07f), Vector3.one * 0.07f, mats.iron);

            bool scare = System.Array.IndexOf(ScareDoorStages, i) >= 0;
            if (scare) scares++;
            var sd = door.AddComponent<SpookyDoor>();
            sd.Setup(pivot, scare, false);
            EditorUtility.SetDirty(sd);
        }

        if (rooms.Count > 0)
            MakeMeshObject("DoorFrames", doorsRoot, SaveMesh(frames.ToMesh("Maze_DoorFrames"), "Maze_DoorFrames"),
                new[] { mats.frame }, true);

        int zones = 0;
        for (int z = 0; z < ScareZones.GetLength(0); z++)
        {
            int r = ScareZones[z, 0], c = ScareZones[z, 1];
            if (!IsOpen(map, r, c)) continue;
            var go = new GameObject("ScareZone_" + (ScareZone.Kind)ScareZones[z, 2]);
            go.transform.SetParent(root, false);
            go.transform.position = CellPos(r, c) + Vector3.up * 1.2f;
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(Cell * 0.7f, 2.4f, Cell * 0.7f);
            var sz = go.AddComponent<ScareZone>();
            sz.Setup((ScareZone.Kind)ScareZones[z, 2]);
            EditorUtility.SetDirty(sz);
            zones++;
        }

        sb.AppendLine("• " + rooms.Count + " portas nas salas das lembranças (" + scares + " com susto) e " + zones + " zonas de terror");
    }

    static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

    static void MakeFragment(Transform parent, char[,] map, Vector2Int cell, int stage, Mats mats)
    {
        int open = 0;
        for (int d = 0; d < 4; d++) if (IsOpen(map, cell.x + DR[d], cell.y + DC[d])) open = d;
        Vector3 back = -DV[open]; // fundo do beco

        var go = new GameObject("Memory_" + (stage + 1) + "_" + StoryData.StageNames[stage]);
        go.transform.SetParent(parent, false);
        go.transform.position = CellPos(cell.x, cell.y) + back * 0.9f;
        go.transform.rotation = Quaternion.LookRotation(DV[open]); // de frente para quem chega

        var pedestal = Prim(PrimitiveType.Cube, "Pedestal", go.transform, new Vector3(0f, 0.45f, 0f), new Vector3(0.55f, 0.9f, 0.55f), mats.frame);
        pedestal.AddComponent<BoxCollider>();

        var visual = new GameObject("Object").transform;
        visual.SetParent(go.transform, false);
        visual.localPosition = new Vector3(0f, 1.2f, 0f);
        switch (stage)
        {
            case 0: // xícara trincada
                Prim(PrimitiveType.Cylinder, "Cup", visual, Vector3.zero, new Vector3(0.14f, 0.08f, 0.14f), mats.wax);
                Prim(PrimitiveType.Cube, "Handle", visual, new Vector3(0.09f, 0f, 0f), new Vector3(0.04f, 0.08f, 0.02f), mats.wax);
                Prim(PrimitiveType.Cylinder, "Saucer", visual, new Vector3(0f, -0.08f, 0f), new Vector3(0.24f, 0.008f, 0.24f), mats.wax);
                break;
            case 1: // retrato rasgado (só metade da moldura)
                Prim(PrimitiveType.Cube, "Frame", visual, Vector3.zero, new Vector3(0.2f, 0.4f, 0.03f), mats.wood);
                Prim(PrimitiveType.Cube, "Photo", visual, new Vector3(0f, 0f, 0.012f), new Vector3(0.15f, 0.34f, 0.012f), mats.wax);
                break;
            case 2: // relógio parado
                var clock = Prim(PrimitiveType.Cylinder, "Body", visual, Vector3.zero, new Vector3(0.28f, 0.02f, 0.28f), mats.iron);
                clock.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                var face = Prim(PrimitiveType.Cylinder, "Face", visual, new Vector3(0f, 0f, 0.022f), new Vector3(0.24f, 0.004f, 0.24f), mats.wax);
                face.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                Prim(PrimitiveType.Cube, "Hour", visual, new Vector3(0.03f, 0.02f, 0.03f), new Vector3(0.012f, 0.07f, 0.005f), mats.iron)
                    .transform.localRotation = Quaternion.Euler(0f, 0f, -50f);
                Prim(PrimitiveType.Cube, "Minute", visual, new Vector3(-0.02f, 0.04f, 0.03f), new Vector3(0.01f, 0.1f, 0.005f), mats.iron)
                    .transform.localRotation = Quaternion.Euler(0f, 0f, 25f);
                break;
            case 3: // carta não enviada
                var letter = Prim(PrimitiveType.Cube, "Letter", visual, Vector3.zero, new Vector3(0.3f, 0.2f, 0.006f), mats.wax);
                letter.transform.localRotation = Quaternion.Euler(-15f, 0f, 8f);
                break;
            default: // chave
                var shaft = Prim(PrimitiveType.Cylinder, "Shaft", visual, Vector3.zero, new Vector3(0.025f, 0.11f, 0.025f), mats.iron);
                shaft.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                Prim(PrimitiveType.Sphere, "Bow", visual, new Vector3(-0.13f, 0f, 0f), new Vector3(0.08f, 0.08f, 0.02f), mats.iron);
                Prim(PrimitiveType.Cube, "Tooth1", visual, new Vector3(0.08f, -0.025f, 0f), new Vector3(0.02f, 0.04f, 0.015f), mats.iron);
                Prim(PrimitiveType.Cube, "Tooth2", visual, new Vector3(0.04f, -0.02f, 0f), new Vector3(0.02f, 0.03f, 0.015f), mats.iron);
                break;
        }

        var lgo = new GameObject("MemoryLight");
        lgo.transform.SetParent(go.transform, false);
        lgo.transform.localPosition = new Vector3(0f, 1.6f, 0.35f);
        var l = lgo.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = new Color(0.7f, 0.78f, 1f);
        l.intensity = 1.5f;
        l.range = 3.8f;
        l.shadows = LightShadows.None;

        var trig = go.AddComponent<SphereCollider>();
        trig.isTrigger = true;
        trig.center = new Vector3(0f, 1.2f, 0f);
        trig.radius = 0.45f;

        var frag = go.AddComponent<MemoryFragment>();
        frag.Setup(stage, visual, l);
        EditorUtility.SetDirty(frag);
    }

    // ═════════════════════════════════════════════════════════════════════
    //  Atmosfera, câmera e HUD
    // ═════════════════════════════════════════════════════════════════════
    static void SetupAtmosphere(GameObject player, StringBuilder sb)
    {
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = FogColor;
        RenderSettings.fogDensity = FogDensity;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = AmbientColor;
        RenderSettings.reflectionIntensity = 0.2f;

        var glow = player.transform.Find("PlayerGlow");
        if (glow != null)
        {
            var gl = glow.GetComponent<Light>();
            if (gl != null)
            {
                gl.intensity = 0.45f;
                gl.range = 6f;
                EditorUtility.SetDirty(gl);
            }
        }

        var oldMist = player.transform.Find("GroundMist");
        if (oldMist != null) Object.DestroyImmediate(oldMist.gameObject);
        MakeParticles("GroundMist", player.transform, new Vector3(0f, 0.25f, 0f), new Vector3(18f, 0.4f, 18f),
            7f, new Vector2(8f, 12f), new Vector2(2.5f, 4.5f), new Color(0.45f, 0.47f, 0.5f, 0.07f), 0.15f, 120, 0.1f);

        sb.AppendLine("• Neblina escura (~15 m de visão), luz ambiente quase nula, névoa rasteira");
    }

    static void FixCamera(GameObject player, StringBuilder sb)
    {
        var cam = player.GetComponentInChildren<Camera>();
        if (cam == null)
        {
            sb.AppendLine("• Câmera não encontrada (pulado)");
            return;
        }

        // A câmera estava em (0.6, 2.2, -1.3): atrás e fora da cápsula do jogador,
        // por isso entrava nas paredes. Volta para os olhos, no eixo do corpo.
        cam.transform.localPosition = new Vector3(0f, 1.6f, 0f);
        cam.orthographic = false;   // sobra da câmera 2D: em ortográfico o plano de corte atravessa as paredes
        cam.fieldOfView = 65f;
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 80f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = FogColor;
        EditorUtility.SetDirty(cam);
        EditorUtility.SetDirty(cam.transform);

        var fx = cam.GetComponent<CameraEffects>();
        if (fx == null) fx = cam.gameObject.AddComponent<CameraEffects>();
        Set(fx, "preventClipping", true);

        var oldDust = cam.transform.Find("DustMotes");
        if (oldDust != null) Object.DestroyImmediate(oldDust.gameObject);
        MakeParticles("DustMotes", cam.transform, new Vector3(0f, 0f, 2.5f), new Vector3(6f, 3f, 5f),
            30f, new Vector2(6f, 10f), new Vector2(0.01f, 0.025f), new Color(0.8f, 0.78f, 0.7f, 0.45f), 0.02f, 300, 0.05f);

        sb.AppendLine("• Câmera nos olhos do jogador + anti-clipping (não entra mais nas paredes)");
    }

    static void BuildHudExtras(GameObject player, char[,] map, MazeExit exit, StringBuilder sb)
    {
        var canvasGO = GameObject.Find("GameCanvas");
        if (canvasGO == null)
        {
            sb.AppendLine("• GameCanvas não encontrado: minimapa e clarão da saída pulados");
            return;
        }
        Transform cv = canvasGO.transform;

        foreach (var n in new[] { "MiniMap", "ExitFade" })
        {
            var old = cv.Find(n);
            if (old != null) Object.DestroyImmediate(old.gameObject);
        }

        // Ordem de desenho: minimapa e clarão ficam ABAIXO do menu e do painel de vitória
        var menu = cv.Find("MainMenuPanel");
        var win = cv.Find("WinPanel");
        int insertAt = cv.childCount;
        if (menu != null) insertAt = Mathf.Min(insertAt, menu.GetSiblingIndex());
        if (win != null) insertAt = Mathf.Min(insertAt, win.GetSiblingIndex());

        // Minimapa
        var mmRT = NewStretchedUI("MiniMap", cv);
        mmRT.SetSiblingIndex(insertAt);
        var mm = mmRT.gameObject.AddComponent<MiniMap>();
        var rows = new string[Rows];
        for (int r = 0; r < Rows; r++)
        {
            var chars = new char[Cols];
            for (int c = 0; c < Cols; c++) chars[c] = map[r, c];
            rows[r] = new string(chars);
        }
        mm.SetMazeData(rows, Cell, CenterCol, player.transform);
        EditorUtility.SetDirty(mm);

        // Clarão branco ao atravessar a porta
        var fadeRT = NewStretchedUI("ExitFade", cv);
        fadeRT.SetSiblingIndex(insertAt + 1);
        var fade = fadeRT.gameObject.AddComponent<Image>();
        fade.color = new Color(1f, 1f, 1f, 0f);
        fade.raycastTarget = false;
        if (exit != null) Set(exit, "fadeImage", fade);

        // Painel de vitória mais sombrio
        if (win != null)
        {
            var img = win.GetComponent<Image>();
            if (img != null) { img.color = new Color(0f, 0f, 0f, 0.96f); EditorUtility.SetDirty(img); }
            var titleT = win.Find("WinTitle");
            var title = titleT != null ? titleT.GetComponent<Text>() : null;
            if (title != null)
            {
                title.supportRichText = true;
                title.text = "VOCÊ ESCAPOU\n<size=34><i>...mas o labirinto ainda lembra de você.</i></size>";
                title.color = new Color(0.82f, 0.88f, 1f);
                title.rectTransform.sizeDelta = new Vector2(1500f, 260f);
                EditorUtility.SetDirty(title);
            }
        }

        sb.AppendLine("• Minimapa circular (canto superior direito) que gira com o jogador");
    }

    static RectTransform NewStretchedUI(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = LayerMask.NameToLayer("UI");
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        return rt;
    }

    static ParticleSystem MakeParticles(string name, Transform parent, Vector3 localPos, Vector3 box,
        float rate, Vector2 lifetime, Vector2 size, Color color, float speed, int max, float noise)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.loop = true;
        main.prewarm = true;
        main.playOnAwake = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime.x, lifetime.y);
        main.startSpeed = speed;
        main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = color;
        main.maxParticles = max;
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        var em = ps.emission;
        em.rateOverTime = rate;

        var sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Box;
        sh.scale = box;

        var nz = ps.noise;
        nz.enabled = noise > 0f;
        nz.strength = noise;
        nz.frequency = 0.3f;

        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.3f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
        col.color = g;

        var rend = go.GetComponent<ParticleSystemRenderer>();
        rend.sharedMaterial = AssetDatabase.GetBuiltinExtraResource<Material>("Default-ParticleSystem.mat");
        rend.renderMode = ParticleSystemRenderMode.Billboard;
        rend.shadowCastingMode = ShadowCastingMode.Off;
        return ps;
    }

    // ═════════════════════════════════════════════════════════════════════
    //  Helpers
    // ═════════════════════════════════════════════════════════════════════
    static void DestroyIfExists(string name)
    {
        var go = GameObject.Find(name);
        if (go != null) Object.DestroyImmediate(go);
    }

    static void EnsureFolder(string path)
    {
        if (!AssetDatabase.IsValidFolder(path))
            AssetDatabase.CreateFolder("Assets", path.Substring("Assets/".Length));
    }

    static void Shuffle<T>(List<T> list, System.Random rng)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            var tmp = list[i]; list[i] = list[j]; list[j] = tmp;
        }
    }

    // Campos [SerializeField] privados: preenchidos por reflexão.
    static void Set(object target, string fieldName, object value)
    {
        var f = target.GetType().GetField(fieldName,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (f == null)
        {
            Debug.LogWarning("[OblivionMazeBuilder] Campo não encontrado: " + target.GetType().Name + "." + fieldName);
            return;
        }
        f.SetValue(target, value);
        var uo = target as Object;
        if (uo != null) EditorUtility.SetDirty(uo);
    }

    // ═════════════════════════════════════════════════════════════════════
    //  Materiais
    // ═════════════════════════════════════════════════════════════════════
    static Mats BuildMaterials()
    {
        var m = new Mats();
        m.wall = GetWallMaterials(false);
        foreach (var w in m.wall)
        {
            w.color = new Color(0.78f, 0.75f, 0.72f);
            w.mainTextureScale = Vector2.one; // UV já vem em metros do mundo
            EditorUtility.SetDirty(w);
        }

        m.floor = GetFloorMaterial(false);
        m.floor.color = new Color(0.7f, 0.68f, 0.66f);
        m.floor.mainTextureScale = Vector2.one;
        m.floor.SetFloat("_Glossiness", 0.32f); // chão úmido reflete a lanterna
        EditorUtility.SetDirty(m.floor);

        Texture wallAlb = m.wall[2].mainTexture, wallNrm = m.wall[2].GetTexture("_BumpMap");
        Texture floorAlb = m.floor.mainTexture, floorNrm = m.floor.GetTexture("_BumpMap");

        m.frame = SimpleMat("Stone_Frame", new Color(0.45f, 0.43f, 0.41f), wallAlb, wallNrm, 0f, 0.1f, null);
        m.wood  = SimpleMat("Door_Wood", new Color(0.32f, 0.2f, 0.12f), floorAlb, floorNrm, 0f, 0.15f, null);
        m.iron  = SimpleMat("Iron_Dark", new Color(0.1f, 0.09f, 0.085f), null, null, 0.7f, 0.35f, null);
        m.glow  = SimpleMat("Exit_Glow", Color.black, null, null, 0f, 0f, ExitColor * 2.5f);
        m.wax   = SimpleMat("Candle_Wax", new Color(0.82f, 0.78f, 0.66f), null, null, 0f, 0.25f, null);
        m.flame = SimpleMat("Candle_Flame", new Color(1f, 0.6f, 0.25f), null, null, 0f, 0f, new Color(1f, 0.5f, 0.15f) * 3f);
        m.body  = SimpleMat("Apparition_Body", new Color(0.01f, 0.01f, 0.01f), null, null, 0f, 0f, null);
        m.eyes  = SimpleMat("Apparition_Eyes", Color.black, null, null, 0f, 0f, new Color(0.85f, 0.9f, 0.95f) * 1.6f);
        m.scratches = DecalMat("Decal_Scratches", 11, true);
        m.stain     = DecalMat("Decal_Stain", 23, false);
        AssetDatabase.SaveAssets();
        return m;
    }

    static Material SimpleMat(string name, Color color, Texture albedo, Texture normal, float metallic, float gloss, Color? emission)
    {
        EnsureFolder(MatFolder);
        string path = MatFolder + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(Shader.Find("Standard"));
            AssetDatabase.CreateAsset(m, path);
        }
        m.color = color;
        m.mainTexture = albedo;
        m.SetTexture("_BumpMap", normal);
        if (normal != null) m.EnableKeyword("_NORMALMAP"); else m.DisableKeyword("_NORMALMAP");
        m.SetFloat("_Metallic", metallic);
        m.SetFloat("_Glossiness", gloss);
        if (emission.HasValue)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", emission.Value);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }
        else
        {
            m.DisableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", Color.black);
        }
        EditorUtility.SetDirty(m);
        return m;
    }

    /// <summary>Material "recortado" (alpha cutout) para marcas coladas nas paredes.</summary>
    static Material DecalMat(string name, int seed, bool scratches)
    {
        string texPath = MatFolder + "/" + name + ".png";
        if (AssetDatabase.LoadAssetAtPath<Texture2D>(texPath) == null)
        {
            var tex = scratches ? GenScratches(256, seed) : GenStain(256, seed);
            System.IO.File.WriteAllBytes(texPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(texPath);
            var imp = AssetImporter.GetAtPath(texPath) as TextureImporter;
            if (imp != null)
            {
                imp.alphaIsTransparency = true;
                imp.wrapMode = TextureWrapMode.Clamp;
                imp.SaveAndReimport();
            }
        }
        var albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);

        var m = SimpleMat(name, Color.white, albedo, null, 0f, scratches ? 0.05f : 0.45f, null);
        m.SetFloat("_Mode", 1f); // Cutout
        m.SetOverrideTag("RenderType", "TransparentCutout");
        m.SetInt("_SrcBlend", (int)BlendMode.One);
        m.SetInt("_DstBlend", (int)BlendMode.Zero);
        m.SetInt("_ZWrite", 1);
        m.EnableKeyword("_ALPHATEST_ON");
        m.DisableKeyword("_ALPHABLEND_ON");
        m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        m.SetFloat("_Cutoff", 0.35f);
        m.renderQueue = (int)RenderQueue.AlphaTest;
        EditorUtility.SetDirty(m);
        return m;
    }

    static Texture2D GenScratches(int n, int seed)
    {
        var rng = new System.Random(seed);
        var px = new Color[n * n];
        Color ink = new Color(0.05f, 0.04f, 0.035f, 1f);

        // Grupos de 4 riscos + 1 cortando (contagem de dias)
        int groups = 4;
        for (int g = 0; g < groups; g++)
        {
            float gx = 20 + (g % 2) * 120 + rng.Next(15);
            float gy = 30 + (g / 2) * 110 + rng.Next(15);
            for (int s = 0; s < 4; s++)
            {
                float x = gx + s * 16 + rng.Next(5);
                Line(px, n, x, gy, x + rng.Next(-6, 7), gy + 70 + rng.Next(15), 2.2f, ink, rng);
            }
            Line(px, n, gx - 8, gy + 10, gx + 70, gy + 60, 2.2f, ink, rng);
        }
        // arranhões soltos
        for (int k = 0; k < 6; k++)
        {
            float x = rng.Next(n), y = rng.Next(n);
            Line(px, n, x, y, x + rng.Next(-40, 40), y + rng.Next(-60, -10), 1.4f, ink, rng);
        }

        var t = new Texture2D(n, n, TextureFormat.RGBA32, true);
        t.SetPixels(px);
        t.Apply();
        return t;
    }

    static void Line(Color[] px, int n, float x0, float y0, float x1, float y1, float th, Color col, System.Random rng)
    {
        float len = Mathf.Max(1f, Vector2.Distance(new Vector2(x0, y0), new Vector2(x1, y1)));
        for (float s = 0; s <= len; s += 0.5f)
        {
            float k = s / len;
            float cx = Mathf.Lerp(x0, x1, k) + (float)(rng.NextDouble() - 0.5) * 1.2f;
            float cy = Mathf.Lerp(y0, y1, k);
            float w = th * (0.6f + 0.4f * Mathf.Sin(k * Mathf.PI)); // afina nas pontas
            int r = Mathf.CeilToInt(w);
            for (int dy = -r; dy <= r; dy++)
                for (int dx = -r; dx <= r; dx++)
                {
                    int x = Mathf.RoundToInt(cx) + dx, y = Mathf.RoundToInt(cy) + dy;
                    if (x < 0 || y < 0 || x >= n || y >= n) continue;
                    if (dx * dx + dy * dy <= w * w) px[y * n + x] = col;
                }
        }
    }

    static Texture2D GenStain(int n, int seed)
    {
        var rng = new System.Random(seed);
        float off = seed * 7.13f;
        var mask = new float[n * n];

        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (float)x / n, v = (float)y / n;
                float d = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.62f)) * 2f;
                float nz = Fbm(u, v, 4, off, 3f);
                mask[y * n + x] = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((0.75f - d - (nz - 0.5f) * 0.6f) * 4f));
            }

        // escorridos para baixo
        for (int k = 0; k < 7; k++)
        {
            int x = (int)(n * (0.3f + 0.4f * (float)rng.NextDouble()));
            int y0 = (int)(n * 0.55f);
            int len = (int)(n * (0.15f + 0.35f * (float)rng.NextDouble()));
            float w0 = 2f + (float)rng.NextDouble() * 3f;
            for (int i = 0; i < len; i++)
            {
                int y = y0 - i;
                if (y < 0) break;
                float w = w0 * (1f - (float)i / len * 0.6f);
                if (i == len - 1) w += 2f; // gota na ponta
                for (int dx = -(int)w; dx <= (int)w; dx++)
                {
                    int xx = x + dx;
                    if (xx >= 0 && xx < n) mask[y * n + xx] = 1f;
                }
            }
        }

        var px = new Color[n * n];
        for (int i = 0; i < px.Length; i++)
        {
            float nz = Fbm((i % n) / (float)n, (i / n) / (float)n, 3, off + 40f, 6f);
            Color c = new Color(0.2f, 0.025f, 0.02f) * Mathf.Lerp(0.55f, 1.15f, nz);
            c.a = mask[i];
            px[i] = c;
        }

        var t = new Texture2D(n, n, TextureFormat.RGBA32, true);
        t.SetPixels(px);
        t.Apply();
        return t;
    }

    // ═════════════════════════════════════════════════════════════════════
    //  Materiais e texturas sujas das paredes/chão (100% geradas por código)
    // ═════════════════════════════════════════════════════════════════════
    static Material[] GetWallMaterials(bool force)
    {
        var mats = new Material[WallVariants];
        for (int i = 0; i < WallVariants; i++)
            mats[i] = GetOrCreateMaterial("Wall_Dirty_" + i, i + 1, false, force);
        return mats;
    }

    static Material GetFloorMaterial(bool force)
    {
        return GetOrCreateMaterial("Floor_Dirty", 100, true, force);
    }

    static Material GetOrCreateMaterial(string name, int seed, bool floor, bool force)
    {
        EnsureFolder(MatFolder);

        string matPath    = MatFolder + "/" + name + ".mat";
        string albedoPath = MatFolder + "/" + name + "_albedo.png";
        string normalPath = MatFolder + "/" + name + "_normal.png";

        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat != null && !force) return mat;

        try
        {
            EditorUtility.DisplayProgressBar("Oblivion", "Gerando textura suja: " + name, 0.5f);

            Texture2D albedo, normal;
            GenerateTextures(seed, floor, out albedo, out normal);
            System.IO.File.WriteAllBytes(albedoPath, albedo.EncodeToPNG());
            System.IO.File.WriteAllBytes(normalPath, normal.EncodeToPNG());
            Object.DestroyImmediate(albedo);
            Object.DestroyImmediate(normal);

            AssetDatabase.ImportAsset(albedoPath);
            AssetDatabase.ImportAsset(normalPath);

            var albedoImp = AssetImporter.GetAtPath(albedoPath) as TextureImporter;
            if (albedoImp != null)
            {
                albedoImp.anisoLevel = 4;
                albedoImp.SaveAndReimport();
            }
            var normalImp = AssetImporter.GetAtPath(normalPath) as TextureImporter;
            if (normalImp != null)
            {
                normalImp.textureType = TextureImporterType.NormalMap;
                normalImp.anisoLevel = 4;
                normalImp.SaveAndReimport();
            }

            var albedoTex = AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath);
            var normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);

            if (mat == null)
            {
                mat = new Material(Shader.Find("Standard"));
                AssetDatabase.CreateAsset(mat, matPath);
            }
            mat.mainTexture = albedoTex;
            mat.SetTexture("_BumpMap", normalTex);
            mat.EnableKeyword("_NORMALMAP");
            mat.SetFloat("_BumpScale", 1f);
            mat.SetFloat("_Metallic", 0f);
            mat.SetFloat("_Glossiness", floor ? 0.22f : 0.08f);
            mat.mainTextureScale = Vector2.one;

            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
        return mat;
    }

    static void GenerateTextures(int seed, bool floor, out Texture2D albedo, out Texture2D normal)
    {
        int n = TexSize;
        float off = seed * 17.31f;

        Color baseCol  = floor ? new Color(0.30f, 0.29f, 0.27f) : new Color(0.42f, 0.40f, 0.35f);
        Color stainCol = new Color(0.20f, 0.14f, 0.08f);  // marrom de infiltração
        Color mossCol  = new Color(0.15f, 0.23f, 0.11f);  // limo esverdeado

        var pixels = new Color[n * n];
        var height = new float[n * n];

        for (int y = 0; y < n; y++)
        {
            float v = (float)y / n;
            for (int x = 0; x < n; x++)
            {
                float u = (float)x / n;

                float h      = Fbm(u, v, 4, off, 4f);          // rugosidade do reboco
                float stain  = Fbm(u, v, 3, off + 50f, 2f);    // manchas grandes
                float blot   = TileNoise(u, v, 10f, 10f, off + 90f);  // pontinhos escuros
                float streak = floor ? 0f : TileNoise(u, v, 26f, 2f, off + 130f); // escorridos verticais

                Color c = baseCol * Mathf.Lerp(0.55f, 1.25f, h);

                float stainMask = Mathf.SmoothStep(0.48f, 0.72f, stain);
                c = Color.Lerp(c, stainCol * Mathf.Lerp(0.7f, 1.2f, h), stainMask * 0.75f);

                if (!floor)
                {
                    c *= 1f - 0.45f * Mathf.SmoothStep(0.60f, 0.85f, streak);

                    // sujeira e limo perto do chão (v = 0 é a base da parede)
                    float low = 1f - Mathf.SmoothStep(0f, 0.4f, v);
                    c = Color.Lerp(c, mossCol * Mathf.Lerp(0.6f, 1.2f, h),
                        low * 0.55f * Mathf.SmoothStep(0.35f, 0.70f, stain));
                    c *= 1f - 0.40f * low;
                }

                c *= 1f - 0.5f * Mathf.SmoothStep(0.68f, 0.85f, blot);

                c.a = 1f;
                pixels[y * n + x] = c;
                height[y * n + x] = h * 0.8f + streak * 0.2f;
            }
        }

        float strength = floor ? 18f : 25f;
        var nm = new Color[n * n];
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                float hl = height[y * n + (x - 1 + n) % n];
                float hr = height[y * n + (x + 1) % n];
                float hd = height[((y - 1 + n) % n) * n + x];
                float hu = height[((y + 1) % n) * n + x];
                Vector3 nv = new Vector3((hl - hr) * strength, (hd - hu) * strength, 1f).normalized;
                nm[y * n + x] = new Color(nv.x * 0.5f + 0.5f, nv.y * 0.5f + 0.5f, nv.z * 0.5f + 0.5f, 1f);
            }
        }

        albedo = new Texture2D(n, n, TextureFormat.RGBA32, false);
        albedo.SetPixels(pixels);
        albedo.Apply();

        normal = new Texture2D(n, n, TextureFormat.RGBA32, false, true);
        normal.SetPixels(nm);
        normal.Apply();
    }

    // Ruído Perlin que se repete sem emenda (mistura 4 cópias deslocadas).
    static float TileNoise(float u, float v, float fx, float fy, float off)
    {
        float a = Mathf.PerlinNoise(u * fx + off,          v * fy + off);
        float b = Mathf.PerlinNoise((u - 1f) * fx + off,   v * fy + off);
        float c = Mathf.PerlinNoise(u * fx + off,          (v - 1f) * fy + off);
        float d = Mathf.PerlinNoise((u - 1f) * fx + off,   (v - 1f) * fy + off);
        return a * (1f - u) * (1f - v) + b * u * (1f - v) + c * (1f - u) * v + d * u * v;
    }

    static float Fbm(float u, float v, int octaves, float off, float baseFreq)
    {
        float sum = 0f, amp = 0.5f, norm = 0f, f = baseFreq;
        for (int i = 0; i < octaves; i++)
        {
            sum += TileNoise(u, v, f, f, off + i * 13.7f) * amp;
            norm += amp;
            amp *= 0.5f;
            f *= 2f;
        }
        float r = sum / norm;
        return Mathf.Clamp01((r - 0.5f) * 1.9f + 0.5f);
    }
}
#endif
