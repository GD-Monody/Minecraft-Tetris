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
            Debug.Log("[density] PASS");
        }
    }
}
