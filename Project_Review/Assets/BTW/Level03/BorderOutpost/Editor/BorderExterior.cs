using UnityEngine;

internal static partial class BorderOutpostBuilder
{
    static void Exterior(Transform ground,Terrain terrain)
    {
        var edge=Group("Sparse distant treeline · outside playable walls",ground);
        var points=new Vector2[]{
            new(-31,-22),new(-35,-15),new(-31,-9),new(-37,-5),new(-33,3),new(-35,10),new(-32,17),new(-36,23),
            new(-29,30),new(-32,36),new(-24,39),new(-16,41),new(-10,38),new(-3,41),new(5,40),new(14,39),new(23,36),
            new(28,40),new(32,30),new(30,23),new(34,17),new(30,11),new(35,5),new(31,-2),new(28,-13),new(33,-20),
            new(31,-27),new(-31,-29)
        };
        for(int i=0;i<points.Length;i++)
        {
            var q=points[i];
            var p=new Vector3(q.x,0,q.y);
            p.y=terrain.SampleHeight(p)+terrain.transform.position.y-.04f;
            Prop(Forest+"/Prefabs/Forest pine "+(char)('A'+i%4),edge,p,(i*137.5f)%360,.72f+(i%5)*.083f);
        }
    }
}
