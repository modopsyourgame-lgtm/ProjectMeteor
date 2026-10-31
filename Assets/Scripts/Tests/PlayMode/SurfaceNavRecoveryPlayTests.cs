using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    public sealed class SurfaceNavRecoveryPlayTests
    {
        TestWorld world;
        [TearDown] public void Cleanup() => world?.Dispose();

        SurfaceMover Mover(Vector3 direction)
        {
            var go = new GameObject("Recovery mover"); world.Track(go);
            var mover = go.AddComponent<SurfaceMover>();
            mover.ExternallyDriven = true;
            mover.RecoveryAllowed = false;
            mover.Configure(world.Gm, world.Planet, direction, SurfaceMoveMode.Ground);
            return mover;
        }

        static Vector3 Offset(Vector3 up, Vector3 tangent, float meters, float radius)
            => Quaternion.AngleAxis(meters / radius * Mathf.Rad2Deg, Vector3.Cross(up, tangent).normalized) * up;

        static double Distance(Vector3 a, Vector3 b, double radius)
        {
            double ax=a.x, ay=a.y, az=a.z, bx=b.x, by=b.y, bz=b.z;
            double am=Math.Sqrt(ax*ax+ay*ay+az*az), bm=Math.Sqrt(bx*bx+by*by+bz*bz);
            ax/=am; ay/=am; az/=am; bx/=bm; by/=bm; bz/=bm;
            double x=ay*bz-az*by, y=az*bx-ax*bz, z=ax*by-ay*bx;
            return Math.Atan2(Math.Sqrt(x*x+y*y+z*z),ax*bx+ay*by+az*bz)*radius;
        }

        static double MinimumDistance(Vector3 from,Vector3 to,Vector3 center,double radius)
        {
            DVec3 a=DVec3.From(from).Normalized,b=DVec3.From(to).Normalized,c=DVec3.From(center).Normalized;
            Func<DVec3,DVec3,double> angle=(x,y)=>Math.Atan2(DVec3.Cross(x,y).Length,DVec3.Dot(x,y));
            double best=Math.Min(angle(a,c),angle(b,c)),length=angle(a,b);
            DVec3 normal=DVec3.Cross(a,b);
            if (normal.Length<1e-12) return best*radius;
            normal=normal.Normalized;
            DVec3 projection=c-normal*DVec3.Dot(c,normal);
            if (projection.Length<1e-12) return best*radius;
            projection=projection.Normalized;
            for (int sign=0;sign<2;sign++)
            {
                DVec3 p=sign==0 ? projection : -projection;
                if (angle(a,p)+angle(p,b)<=length+1e-10) best=Math.Min(best,angle(p,c));
            }
            return best*radius;
        }

        [Test]
        public void ArbitraryOrientationsReachTheStopRingDespiteFloatDirectionQuantization()
        {
            world=TestWorld.Create();
            var mover=Mover(Vector3.up);
            var random=new System.Random(613207);
            const float stop=6.3f;
            for (int sample=0;sample<256;sample++)
            {
                Vector3 goal=SphereMath.RandomUnitVector(random);
                Vector3 tangent=Vector3.ProjectOnPlane(SphereMath.RandomUnitVector(random),goal).normalized;
                Vector3 start=Offset(goal,tangent,stop+.002f+(float)random.NextDouble()*.02f,world.Planet.Radius);
                mover.Configure(world.Gm,world.Planet,start,SurfaceMoveMode.Ground);
                mover.SetDestination(goal,stop);
                for (int step=0;step<10&&!mover.Reached;step++) mover.SimStep(.1f);
                Assert.IsTrue(mover.Reached,"terminal sample "+sample+" residual "+mover.RemainingDistance);
                double actual=Distance(mover.LocalDirection,goal,world.Planet.Radius);
                Assert.That(actual,Is.InRange(stop-.002,stop+.002),"independent double stop-ring sample "+sample);
            }
        }

        [Test]
        public void RepeatingTheSameDestinationPreservesTheStuckClockAndLocalAStarPath()
        {
            world=TestWorld.Create();
            float radius=world.Planet.Radius;
            Func<float,float,Vector3> at=(x,z)=>
            {
                Vector3 offset=new Vector3(x,0,z);
                return Offset(Vector3.up,offset.normalized,offset.magnitude,radius);
            };
            for (int z=-4;z<=21;z+=5)
            {
                world.SpawnTurret(at(-7,z)); world.SpawnTurret(at(7,z));
            }
            for (int x=-7;x<=7;x+=3) world.SpawnTurret(at(x,-4));
            SurfaceMover mover=Mover(at(0,2));
            Vector3 goal=at(0,-18);
            for (int step=0;step<1000&&!mover.Reached;step++)
            {
                mover.SetDestination(goal,0);
                mover.SimStep(.1f);
            }
            Assert.IsTrue(mover.Reached,"repeated goal must not prevent recovery");
            Assert.Greater(mover.PathSearchCount,0,"the closed side of the cup requires the local-search fallback");
            Assert.Less(Distance(mover.LocalDirection,goal,radius),.005);
        }

        [Test]
        public void ArbitraryHeadquartersStopRingsAreReachedWithoutUnnecessaryLocalSearch()
        {
            world=TestWorld.Create(withHeadquarters:true);
            Planet body=world.Planet;
            Headquarters hq=world.Gm.Headquarters;
            SurfaceMover mover=Mover(Vector3.up);
            var random=new System.Random(620181);
            float stop=hq.FootprintRadius+world.Config.nav.agentRadius+world.Config.nav.clearance;
            for (int sample=0;sample<128;sample++)
            {
                Vector3 goal=SphereMath.RandomUnitVector(random);
                hq.transform.SetPositionAndRotation(body.transform.TransformPoint(goal*body.Radius),SphereMath.SurfaceRotation(goal,Vector3.forward));
                goal=body.transform.InverseTransformPoint(hq.transform.position).normalized;
                Vector3 tangent=Vector3.ProjectOnPlane(SphereMath.RandomUnitVector(random),goal).normalized;
                mover.Configure(world.Gm,body,Offset(goal,tangent,20,body.Radius),SurfaceMoveMode.Ground);
                mover.SetDestination(goal,stop);
                for (int step=0;step<100&&!mover.Reached;step++) mover.SimStep(.1f);
                Assert.IsTrue(mover.Reached,"HQ stop-ring orientation "+sample);
                Assert.AreEqual(0,mover.PathSearchCount,"a clear radial arrival must not orbit the target before A*");
                Assert.That(Distance(mover.LocalDirection,goal,body.Radius),Is.InRange(stop-.002,stop+.002));
            }
        }

        ResourceNode IsolatedTree()
        {
            var nodes=new List<ResourceNode>();
            var neighbors=new List<ResourceObstacle>();
            for (int y=62;y<72;y++) for (int x=62;x<72;x++)
            {
                ResourceMath.GenerateCell(world.Config.resources,world.Planet.Radius,new ChunkId(2,world.Config.resources.cellDepth,x,y),nodes);
                for (int i=0;i<nodes.Count;i++)
                {
                    ResourceNode node=nodes[i];
                    if (node.Kind!=ResourceKind.Wood) continue;
                    world.Gm.Resources.QueryObstacles(world.Planet,world.Planet.transform.TransformPoint(node.LocalDirection*world.Planet.Radius),8,neighbors);
                    if (neighbors.Count==1) return node;
                }
            }
            Assert.Fail("seed must provide an isolated tree"); return default;
        }

        [Test]
        public void RegrowingTreeUnderAnIdleAgentIsDetectedAndEscapedWithoutEnteringItsNeighbor()
        {
            world=TestWorld.Create(c=>
            {
                c.resources.spawnClearRadius=0; c.resources.orePerHectare=0; c.resources.treeRegrowSeconds=1;
            },withResources:true);
            ResourceNode tree=IsolatedTree();
            var handle=new ResourceHandle(world.Planet,tree.Id);
            Assert.IsTrue(world.Gm.Resources.TryGather(handle,out _));
            SurfaceMover mover=Mover(tree.LocalDirection);
            Vector3 tangent=Vector3.ProjectOnPlane(Vector3.forward,tree.LocalDirection).normalized;
            Vector3 neighborDirection=Offset(tree.LocalDirection,tangent,4,world.Planet.Radius);
            WirePole neighbor=world.SpawnWirePole(neighborDirection);
            mover.SetDestination(tree.LocalDirection,0);
            mover.SimStep(.1f); // 고갈된 셀의 캐시를 실제로 만든다.
            Assert.AreEqual(0,mover.DepenetrationStepCount);
            world.Gm.SetPlayTime(1);
            mover.SimStep(.1f); // 도착해 서 있던 상태에서도 새 겹침을 먼저 해소한다.
            Assert.Greater(mover.DepenetrationStepCount,0);
            Assert.IsTrue(world.Gm.Resources.IsAvailable(handle));
            mover.SetDestination(Offset(tree.LocalDirection,tangent,20,world.Planet.Radius),0);
            AssertEscapes(mover,tree.LocalDirection,tree.Radius,neighbor,neighborDirection);
        }

        [Test]
        public void ANewBuildingUnderAnAgentEscapesMonotonicallyAndDoesNotCrossAnotherBuilding()
        {
            world=TestWorld.Create();
            Vector3 center=Vector3.up;
            SurfaceMover mover=Mover(center);
            mover.SetDestination(center,0); mover.SimStep(.1f);
            Vector3 neighborDirection=Offset(center,Vector3.forward,4,world.Planet.Radius);
            WirePole neighbor=world.SpawnWirePole(neighborDirection);
            Turret introduced=world.SpawnTurret(center);
            mover.SetDestination(Offset(center,Vector3.forward,20,world.Planet.Radius),0);
            AssertEscapes(mover,center,introduced.FootprintRadius,neighbor,neighborDirection);
            Assert.Greater(mover.DepenetrationStepCount,0);
        }

        void AssertEscapes(SurfaceMover mover,Vector3 introduced,float obstacleRadius,Building neighbor,Vector3 neighborDirection)
        {
            double previous=Distance(mover.LocalDirection,introduced,world.Planet.Radius);
            double required=obstacleRadius+world.Config.nav.agentRadius+world.Config.nav.clearance;
            int steps=0;
            while (previous<required-.002&&steps<100)
            {
                Vector3 before=mover.LocalDirection;
                mover.SimStep(.1f); steps++;
                double distance=Distance(mover.LocalDirection,introduced,world.Planet.Radius);
                Assert.GreaterOrEqual(distance+.002,previous,"externally introduced overlap must decrease monotonically");
                double neighborDistance=MinimumDistance(before,mover.LocalDirection,neighborDirection,world.Planet.Radius);
                Assert.GreaterOrEqual(neighborDistance+.002,neighbor.FootprintRadius+world.Config.nav.agentRadius,
                    "recovery must not create an unrelated building overlap");
                previous=distance;
            }
            Assert.GreaterOrEqual(previous,required-.002,"escape must finish in less than ten game seconds");
            Assert.Less(steps,100);
        }
    }
}
