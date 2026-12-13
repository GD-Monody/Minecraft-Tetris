using UnityEngine;

namespace MinecraftTetris.EditorTools
{
    // Run in a fresh editor process with -mobile -executeMethod MinecraftTetris.EditorTools.MobileGridCheck.Run
    public static class MobileGridCheck
    {
        static void Check(GridView view, int faces, int batches, int separate)
        {
            view.SendMessage("LateUpdate");
            int count=0, meshes=0, cells=0;
            foreach (var r in view.GetComponentsInChildren<MeshRenderer>())
            {
                if (!r.enabled) continue;
                if (r.name != "Settled") { cells++; continue; }
                meshes++;
                var m = r.GetComponent<MeshFilter>().sharedMesh;
                count += m.triangles.Length/6;
                if (m.vertexCount != m.uv.Length || m.vertexCount != m.normals.Length)
                    throw new System.Exception("Missing face data");
            }
            Debug.Log("[density] faces="+count+" chunks="+meshes+" separate="+cells);
            if (count!=faces || batches!=meshes || separate!=cells)
                throw new System.Exception("Unexpected grid geometry, expected "+faces+"/"+batches+"/"+separate);
        }

        public static void Run()
        {
            MobileMode.Detect();
            if (!MobileMode.Enabled) throw new System.Exception("Requires -mobile");
            var grid = new Grid(10,20,10);
            Fluids.Init();
            Fluids.Prepare(grid);
            var view = new GameObject("GridCheck").AddComponent<GridView>();
            view.Setup(grid);
            Check(view,0,0,0);
            int id = BlockCatalog.IronBlockId;
            for (int x=0;x<10;x++)
                for (int y=0;y<10;y++)
                    for (int z=0;z<10;z++)
                    {
                        grid.Set(x,y,z,id);
                        grid.SetRotationCode(x,y,z,PieceRotation.FromYaw((x+y+z)%4).Code);
                    }
            view.RefreshAll();
            Check(view,600,8,0);
            view.RefreshAll();
            Check(view,600,8,0);
            grid.Set(7,7,7,0);
            view.RefreshAll();
            Check(view,606,8,0);
            grid.Set(7,7,7,BlockCatalog.GlassId);
            view.RefreshAll();
            Check(view,606,8,1);
            grid.Set(7,7,7,id);
            view.RefreshAll();
            view.SetFocusZ(0);
            Check(view,240,4,900);
            view.SetFocusZ(-1);
            Check(view,600,8,0);
            view.SetCellFlash(7,7,7,true);
            Check(view,606,8,1);
            view.SetCellFlash(7,7,7,false);
            Check(view,600,8,0);
            view.SetCellDropping(9,9,9,id,3);
            Check(view,600,8,1);
            grid.Clear();
            view.RefreshAll();
            Check(view,0,0,0);
            Fluids.SetAmount(3,3,3,4,Fluids.WaterId);
            view.RefreshAll();
            Check(view,0,0,1);
            Object.DestroyImmediate(view.gameObject);

            // 地台网格的绕序校验：Cull Back 之后法线必须朝外，否则正面/顶面被剔掉
            // （真机踩过：底座缺了一块）。逐三角形算法线与「面中心 - 盒中心」点积，
            // 朝外为正。AddBox 的六个面都该过。
            var frameGo = new GameObject("FrameCheck");
            var frame = frameGo.AddComponent<GridFrame>();
            frame.Build(10, 20, 1);
            var floor = frameGo.transform.Find("FrameFloor");
            if (floor == null) throw new System.Exception("FrameFloor missing");
            var fm = floor.GetComponent<MeshFilter>().sharedMesh;
            Vector3[] fv = fm.vertices;
            int[] ft = fm.triangles;
            // 地台是 10 个整格小盒沿 x 排开（y=-1，z 从 -0.64 到 0.36）。
            // 面是轴对齐的：法线主轴分量最大。所属小盒的 x 取「面 x 沿法线 x 反方向
            // 退半格再取整」——端面正好落在两格边界上，直接 Round 会归错盒子。
            // 法线必须背离盒心（点积 > 0），否则 Cull Back 会把这个面剔掉。
            int bad = 0;
            for (int i = 0; i < ft.Length; i += 3)
            {
                Vector3 a = fv[ft[i]], b = fv[ft[i+1]], c = fv[ft[i+2]];
                Vector3 n = Vector3.Cross(b - a, c - a);
                Vector3 mid = (a + b + c) / 3f;
                float nx = Mathf.Abs(n.x) >= Mathf.Abs(n.y) && Mathf.Abs(n.x) >= Mathf.Abs(n.z)
                    ? Mathf.Sign(n.x) : 0f;
                float boxX = Mathf.Round(mid.x - nx * 0.5f);
                Vector3 boxCenter = new Vector3(boxX, -1f, -0.14f);
                if (Vector3.Dot(n, mid - boxCenter) <= 0f) bad++;
            }
            Object.DestroyImmediate(frameGo);
            if (bad > 0) throw new System.Exception("FrameFloor inward triangles: " + bad);
            Debug.Log("[density] frame floor winding OK (" + ft.Length / 3 + " tris)");
            Debug.Log("[density] PASS");
        }
    }
}
