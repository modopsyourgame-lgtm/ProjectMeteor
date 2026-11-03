using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    public readonly struct ResourceNodeId : IEquatable<ResourceNodeId>
    {
        public readonly ChunkId Cell;
        public readonly int Slot;
        public ResourceNodeId(ChunkId cell, int slot) { Cell = cell; Slot = slot; }
        public bool Equals(ResourceNodeId other) => Cell.Equals(other.Cell) && Slot == other.Slot;
        public override bool Equals(object obj) => obj is ResourceNodeId other && Equals(other);
        public override int GetHashCode() => unchecked(Cell.GetHashCode() * 397 ^ Slot);
        public static bool operator ==(ResourceNodeId a, ResourceNodeId b) => a.Equals(b);
        public static bool operator !=(ResourceNodeId a, ResourceNodeId b) => !a.Equals(b);
        public override string ToString() => Cell + "/" + Slot;
    }

    public readonly struct ResourceNode
    {
        public readonly ResourceNodeId Id;
        public readonly ResourceKind Kind;
        public readonly Vector3 LocalDirection;
        public readonly float Radius, Height, Yaw, Scale;
        public ResourceNode(ResourceNodeId id, ResourceKind kind, Vector3 localDirection, float radius, float height, float yaw = 0f, float scale = 1f)
        { Id = id; Kind = kind; LocalDirection = localDirection.normalized; Radius = radius; Height = height; Yaw = yaw; Scale = scale; }
    }

    public readonly struct ResourceHandle : IEquatable<ResourceHandle>
    {
        public readonly CelestialBody Body;
        public readonly ResourceNodeId Id;
        public ResourceHandle(CelestialBody body, ResourceNodeId id) { Body = body; Id = id; }
        public bool Equals(ResourceHandle other) => Body == other.Body && Id == other.Id;
        public override bool Equals(object obj) => obj is ResourceHandle other && Equals(other);
        public override int GetHashCode() => unchecked((Body != null ? Body.GetInstanceID() : 0) * 397 ^ Id.GetHashCode());
        public static bool operator ==(ResourceHandle a, ResourceHandle b) => a.Equals(b);
        public static bool operator !=(ResourceHandle a, ResourceHandle b) => !a.Equals(b);
    }

    public readonly struct ResourceHit
    {
        public readonly ResourceHandle Handle;
        public readonly ResourceNode Node;
        public readonly float Distance;
        public readonly Vector3 WorldPosition;
        public ResourceHit(ResourceHandle handle, ResourceNode node, float distance, Vector3 worldPosition)
        { Handle = handle; Node = node; Distance = distance; WorldPosition = worldPosition; }
    }

    public readonly struct ResourceObstacle
    {
        public readonly Vector3 LocalDirection;
        public readonly float Radius;
        public ResourceObstacle(Vector3 direction, float radius) { LocalDirection = direction; Radius = radius; }
    }

    /// <summary>고정 깊이 자원 셀의 선택·생성. 천체 포즈와 조회 순서는 결과에 영향을 주지 않는다.</summary>
    public static class ResourceMath
    {
        public static void CellsInCap(Vector3 localDir, double angleRadians, int depth, List<ChunkId> output)
        {
            output.Clear();
            Vector3 direction = localDir.sqrMagnitude > 0f ? localDir.normalized : Vector3.up;
            double angle = double.IsNaN(angleRadians) ? 0.0 : Math.Max(0.0, Math.Min(Math.PI, angleRadians));
            int target = Math.Max(0, Math.Min(10, depth));
            for (int face = 0; face < CubeSphere.FaceCount; face++) Visit(new ChunkId(face,0,0,0), direction, angle, target, output);
        }

        static void Visit(ChunkId cell, Vector3 direction, double angle, int depth, List<ChunkId> output)
        {
            ChunkLod.NodeBounds(cell,out double x,out double y,out double z,out double cone);
            double dot = Math.Max(-1.0, Math.Min(1.0, x*direction.x+y*direction.y+z*direction.z));
            if (Math.Acos(dot) > angle + cone + LodSettings.FloatSafetyRad) return;
            if (cell.Depth == depth) { output.Add(cell); return; }
            for (int child=0;child<4;child++) Visit(cell.Child(child),direction,angle,depth,output);
        }

        /// <summary>
        /// 광선 구간 [0, maxDistance] 이 노드의 선택 영역 상자(반폭 radius, 반높이 height/2)를 감싸는 구와 만나는가 (7차 3단계, 채집 홀드 중 TryPick 의 빠른 거절).
        /// 구 반지름 = 상자 반 대각선 sqrt(2r² + (h/2)²) 에 2% 여유를 둔 보수적 값이라 상자와 만나는 광선은 항상 true 다 (false 면 상자 검사를 건너뛰어도 결과가 같다). direction 은 단위 벡터.
        /// </summary>
        public static bool RayMayHitNode(Vector3 origin, Vector3 direction, float maxDistance, Vector3 center, float radius, float height)
        {
            float boundSqr = (2f * radius * radius + height * height * .25f) * 1.02f + 1e-4f;
            Vector3 toCenter = center - origin;
            float along = Mathf.Clamp(Vector3.Dot(toCenter, direction), 0f, Mathf.Max(0f, maxDistance));
            return (toCenter - direction * along).sqrMagnitude <= boundSqr;
        }

        public static void GenerateCell(ResourceConfig cfg, float bodyRadius, ChunkId cell, List<ResourceNode> output)
        {
            output.Clear();
            if (cfg == null || !(bodyRadius > 0f) || float.IsInfinity(bodyRadius) || cell.Face < 0 || cell.Face >= CubeSphere.FaceCount || cell.Depth < 0 || cell.Depth > 10) return;
            int side=1<<cell.Depth;
            if (cell.X<0||cell.Y<0||cell.X>=side||cell.Y>=side) return;
            double trees = Positive(cfg.treesPerHectare), ore = Positive(cfg.orePerHectare), density = trees + ore;
            if (density <= 0.0) return;
            CubeSphere.UvRange(cell,out double u0,out double v0,out double u1,out double v1);
            Vector3 c00=CubeSphere.Direction(cell.Face,u0,v0), c10=CubeSphere.Direction(cell.Face,u1,v0);
            Vector3 c11=CubeSphere.Direction(cell.Face,u1,v1), c01=CubeSphere.Direction(cell.Face,u0,v1);
            Vector3 center=CubeSphere.Direction(cell.Face,(u0+u1)*.5,(v0+v1)*.5);
            Vector3 n0=Inward(cell.Face,u0,v0,u1,v0,center), n1=Inward(cell.Face,u1,v0,u1,v1,center);
            Vector3 n2=Inward(cell.Face,u1,v1,u0,v1,center), n3=Inward(cell.Face,u0,v1,u0,v0,center);
            double area=(TriangleArea(c00,c10,c11)+TriangleArea(c00,c11,c01))*bodyRadius*bodyRadius;
            double spacing=Math.Max(.1,Positive(cfg.minSpacing))+bodyRadius*2e-7;
            double margin=spacing*.5/bodyRadius;
            double minEdgeDot=Math.Sin(Math.Min(Math.PI*.5,margin));
            double size=Math.Sqrt(area), usable=Math.Max(0.0,1.0-spacing/Math.Max(spacing,size));
            usable*=usable;
            if (usable <= 0.0) return;
            double target=density*area/10000.0/usable;
            int cap=Math.Max(1,cfg.maxLoadedNodes);
            int grid=(int)Math.Ceiling(Math.Sqrt(Math.Min(target,cap)*4.0));
            grid=Math.Max(1,grid);
            double centerWeight=DensityWeight((u0+u1)*.5,(v0+v1)*.5);
            double probability=target/(grid*(double)grid);
            double minChord=2.0*Math.Sin(Math.Min(Math.PI,spacing/bodyRadius)*.5);
            double minSqr=minChord*minChord;
            for (int slot=0;slot<grid*grid && output.Count<cap;slot++)
            {
                ulong hash=WorldHash.Hash(cfg.seed,cell.Face,cell.Depth,cell.X,cell.Y,slot);
                // 후보 번호는 수락 여부와 무관하다. 경계 절반 간격 + 셀 내부 거리 검사로 면 이음새까지 보장한다.
                double u=u0+(slot%grid+WorldHash.To01(WorldHash.Mix(hash+1)))/grid*(u1-u0);
                double v=v0+(slot/grid+WorldHash.To01(WorldHash.Mix(hash+2)))/grid*(v1-v0);
                if (WorldHash.To01(WorldHash.Mix(hash+3)) >= probability*DensityWeight(u,v)/centerWeight) continue;
                Vector3 direction=CubeSphere.Direction(cell.Face,u,v).normalized;
                if (Vector3.Dot(direction,n0)<minEdgeDot || Vector3.Dot(direction,n1)<minEdgeDot || Vector3.Dot(direction,n2)<minEdgeDot || Vector3.Dot(direction,n3)<minEdgeDot) continue;
                bool close=false;
                for (int i=0;i<output.Count;i++) if ((output[i].LocalDirection-direction).sqrMagnitude<minSqr) { close=true; break; }
                if (close) continue;
                ResourceKind kind=WorldHash.To01(WorldHash.Mix(hash+4)) < trees/density ? ResourceKind.Wood : ResourceKind.Ore;
                output.Add(new ResourceNode(new ResourceNodeId(cell,slot),kind,direction,
                    kind==ResourceKind.Wood ? SafeSize(cfg.treeRadius) : SafeSize(cfg.oreRadius),
                    kind==ResourceKind.Wood ? SafeSize(cfg.treeHeight) : SafeSize(cfg.oreHeight),WorldHash.To01(WorldHash.Mix(hash+5))*360f));
            }
        }

        static Vector3 Inward(int face,double u0,double v0,double u1,double v1,Vector3 center)
        {
            // 작은 셀의 코너 차이를 float로 먼저 빼면 경계 여백이 수 mm 줄 수 있으므로 법선까지 double로 계산한다.
            CubeSphere.Direction(face,u0,v0,out double ax,out double ay,out double az);
            CubeSphere.Direction(face,u1,v1,out double bx,out double by,out double bz);
            double x=ay*bz-az*by,y=az*bx-ax*bz,z=ax*by-ay*bx;
            double inverse=1.0/Math.Sqrt(x*x+y*y+z*z);
            if (x*center.x+y*center.y+z*center.z<0.0) inverse=-inverse;
            return new Vector3((float)(x*inverse),(float)(y*inverse),(float)(z*inverse));
        }

        static double TriangleArea(Vector3 a,Vector3 b,Vector3 c)
        {
            double crossX=(double)b.y*c.z-(double)b.z*c.y, crossY=(double)b.z*c.x-(double)b.x*c.z, crossZ=(double)b.x*c.y-(double)b.y*c.x;
            double numerator=Math.Abs(a.x*crossX+a.y*crossY+a.z*crossZ);
            double denominator=1.0+Dot(a,b)+Dot(b,c)+Dot(c,a);
            return 2.0*Math.Atan2(numerator,denominator);
        }
        static double Dot(Vector3 a,Vector3 b) => (double)a.x*b.x+(double)a.y*b.y+(double)a.z*b.z;
        static double DensityWeight(double u,double v)
        { double a=Math.Tan((u-.5)*Math.PI*.5), b=Math.Tan((v-.5)*Math.PI*.5); return (1+a*a)*(1+b*b)/Math.Pow(1+a*a+b*b,1.5); }
        static double Positive(float value) => float.IsNaN(value)||float.IsInfinity(value) ? 0.0 : Math.Max(0.0,value);
        static float SafeSize(float value) => (float)Math.Max(.1,Positive(value));
    }
}
