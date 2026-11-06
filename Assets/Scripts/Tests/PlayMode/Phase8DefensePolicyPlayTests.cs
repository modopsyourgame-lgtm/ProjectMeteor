using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    public sealed class Phase8DefensePolicyPlayTests
    {
        TestWorld world;
        [TearDown] public void Cleanup() => world?.Dispose();

        [TestCase(BuildingKind.Turret,CombatTargetKind.GroundEnemy,150f)]
        [TestCase(BuildingKind.Turret,CombatTargetKind.Nest,150f)]
        [TestCase(BuildingKind.Turret,CombatTargetKind.AirEnemy,150f)]
        [TestCase(BuildingKind.Turret,CombatTargetKind.Meteor,300f)]
        [TestCase(BuildingKind.Turret,CombatTargetKind.InvasionShip,300f)]
        [TestCase(BuildingKind.Laser,CombatTargetKind.GroundEnemy,200f)]
        [TestCase(BuildingKind.Laser,CombatTargetKind.AirEnemy,200f)]
        [TestCase(BuildingKind.Laser,CombatTargetKind.Meteor,600f)]
        [TestCase(BuildingKind.Laser,CombatTargetKind.InvasionShip,600f)]
        [TestCase(BuildingKind.MissileLauncher,CombatTargetKind.Meteor,1500f)]
        [TestCase(BuildingKind.MissileLauncher,CombatTargetKind.InvasionShip,1500f)]
        public void InclusiveWeaponBoundaries_UseTheActualActorCentre(BuildingKind weapon,CombatTargetKind kind,float boundary)
        {
            world=TestWorld.Create(c=> { c.planet.rotationSpeedDeg=0; c.detection.baseAltitude=5000; });
            Building owner=world.SpawnBuilding(weapon,Vector3.up);
            Vector3 muzzle=world.SurfacePoint(Vector3.up)+Vector3.up*20;
            ICombatTarget target;
            switch(kind)
            {
                case CombatTargetKind.Meteor: target=world.SpawnMeteor(MeteorSize.Medium,muzzle); break;
                case CombatTargetKind.InvasionShip: target=InvasionShip.Spawn(world.Gm,world.Planet,Vector3.up,0,0); break;
                case CombatTargetKind.Nest: target=Nest.Spawn(world.Gm,world.Planet,Vector3.up,17); break;
                default: target=Enemy.Spawn(world.Gm,kind==CombatTargetKind.AirEnemy ? EnemyKind.Drone : EnemyKind.Spider,world.Planet,Vector3.up); break;
            }
            Assert.AreEqual(kind,target.Kind);
            foreach(float delta in new[] {-.1f,0f,.1f})
            {
                Vector3 center=muzzle+Vector3.right*(boundary+delta);
                ((Component)target).transform.position+=center-target.TargetPosition;
                Physics.SyncTransforms();
                Assert.AreEqual(center.x,target.TargetPosition.x,.001f);
                Assert.AreEqual(delta<=0,TargetSelector.InDefenseRange(owner,target,muzzle));
                Assert.AreEqual(delta<=0,TargetSelector.CanEngage(owner,target,muzzle));
            }
        }

        [TestCase(EnemyKind.Spider)]
        [TestCase(EnemyKind.Drone)]
        public void OppositeHemisphereTroopRequiresRadarCoveringItsGroundProjection(EnemyKind kind)
        {
            world=TestWorld.Create(asteroids:true);
            MissileLauncher launcher=(MissileLauncher)world.SpawnBuilding(BuildingKind.MissileLauncher,Vector3.up);
            world.PowerUp(launcher);
            Enemy enemy=Enemy.Spawn(world.Gm,kind,world.Planet,Vector3.down);
            Vector3 muzzle=launcher.MuzzleWorldPosition;
            Assert.IsTrue(TargetSelector.UsesLoft(launcher,enemy));
            Assert.IsFalse(TargetSelector.CanEngage(launcher,enemy,muzzle));
            Radar nearLauncher=world.SpawnRadar(world.Offset(Vector3.up,40,Vector3.forward));
            world.PowerUp(nearLauncher);
            Assert.IsNull(TargetSelector.SelectForDefense(launcher,muzzle,TurretTargetMode.Nearest));
            Radar remote=world.SpawnRadar(world.Offset(Vector3.down,40,Vector3.forward));
            Assert.IsFalse(TargetSelector.CanEngage(launcher,enemy,muzzle));
            world.PowerUp(remote);
            Assert.IsTrue(TargetSelector.CanEngage(launcher,enemy,muzzle));
            Assert.AreSame(enemy,TargetSelector.SelectForDefense(launcher,muzzle,TurretTargetMode.Nearest));
            Assert.IsFalse(TargetSelector.HasLineOfFire(enemy,muzzle,launcher.transform),"actual direct chord is obstructed by the planet");
            remote.Break();
            Assert.IsNull(TargetSelector.SelectForDefense(launcher,muzzle,TurretTargetMode.Nearest));
        }

        [Test]
        public void UnstreamedTreesBlockDirectFireUntilTheActualTreeIsGone()
        {
            world=TestWorld.Create(c=>c.resources.spawnClearRadius=0,withResources:true);
            ResourceField field=world.Gm.Resources;
            var nodes=new List<ResourceNode>();
            ResourceNode tree=default; bool found=false;
            for(int x=62;x<72&&!found;x++) for(int y=62;y<72&&!found;y++)
            {
                field.GetNodes(world.Planet,new ChunkId(2,world.Config.resources.cellDepth,x,y),nodes);
                foreach(ResourceNode node in nodes) if(node.Kind==ResourceKind.Wood) { tree=node; found=true; break; }
            }
            Assert.IsTrue(found); Assert.AreEqual(0,field.LoadedCellCount,"no renderer cell has been streamed for the distant shot");
            Vector3 up=tree.LocalDirection;
            Vector3 center=world.SurfacePoint(up)+up*(tree.Height*.5f);
            Vector3 tangent=Vector3.Cross(up,Mathf.Abs(up.y)<.9f?Vector3.up:Vector3.right).normalized;
            Vector3 from=center-tangent*(tree.Radius+2),to=center+tangent*(tree.Radius+2);
            Enemy enemy=Enemy.Spawn(world.Gm,EnemyKind.Spider,world.Planet,up);
            enemy.transform.position+=to-enemy.TargetPosition;
            Physics.SyncTransforms();
            Assert.IsTrue(field.TreeBlocksSegment(world.Planet,from,enemy.TargetPosition));
            Assert.IsFalse(TargetSelector.HasLineOfFire(enemy,from,null));
            field.ClearDisc(world.Planet,world.SurfacePoint(up),tree.Radius+5);
            Assert.IsFalse(field.IsAvailable(new ResourceHandle(world.Planet,tree.Id)));
            Assert.IsFalse(field.TreeBlocksSegment(world.Planet,from,enemy.TargetPosition));
            Assert.IsTrue(TargetSelector.HasLineOfFire(enemy,from,null));
            Assert.AreEqual(0,field.LoadedCellCount);
        }

        [Test]
        public void LaserReleasesReservedPowerWhenAnAcquiredGroundTargetGoesBehindCover()
        {
            world = TestWorld.Create(c => c.planet.rotationSpeedDeg = 0);
            var laser = (Laser)world.SpawnBuilding(BuildingKind.Laser, Vector3.up);
            world.PowerUp(laser);
            Vector3 local = world.Offset(Vector3.up, 45, Vector3.forward);
            var enemy = Enemy.Spawn(world.Gm, EnemyKind.Spider, world.Planet, local);
            laser.Tick(.01f);
            Assert.IsTrue(laser.IsEngaging && laser.BeamActive);
            Assert.AreEqual(world.Config.laser.energyConsumption, laser.Grid.Consumption);
            float hp = enemy.Health;

            var wall = new GameObject("Cover between emitter and acquired enemy", typeof(BoxCollider));
            world.Track(wall);
            wall.transform.position = (laser.EmitterWorldPosition + enemy.TargetPosition) * .5f;
            wall.GetComponent<BoxCollider>().size = Vector3.one * 5;
            for (int i = 0; i < 3; i++)
            {
                laser.Tick(.1f);
                Assert.IsTrue(enemy.IsTargetable);
                Assert.IsFalse(laser.IsEngaging); Assert.IsFalse(laser.BeamActive);
                Assert.AreEqual(0, laser.Grid.Consumption);
                Assert.AreEqual(hp, enemy.Health);
            }
            wall.SetActive(false);
            laser.Tick(.1f);
            Assert.IsTrue(laser.IsEngaging && laser.BeamActive);
            Assert.Less(enemy.Health, hp);
        }

        [Test]
        public void BlockedShortSidestepsKeepTheMeleeAttack_OpeningOneSideAllowsOrdinaryWalking()
        {
            world=TestWorld.Create(c=>
            {
                c.planet.rotationSpeedDeg=0; c.enemy.meleeRepositionDelay=.25f;
                c.nest.footprintRadius=.55f;
            },withHeadquarters:true);
            Building hq=world.Gm.Headquarters;
            Vector3 up=world.Planet.UpAt(hq.transform.position), forward=hq.transform.forward;
            float r=hq.FootprintRadius+world.Config.nav.agentRadius+
                (world.Config.nav.clearance+world.Config.enemy.Get(EnemyKind.Spider).attackRange)*.5f;
            Vector3 initial=world.Offset(up,r,forward);
            Enemy spider=Enemy.Spawn(world.Gm,EnemyKind.Spider,world.Planet,initial);
            float angle=world.Config.enemy.meleeRepositionStep/r*Mathf.Rad2Deg;
            Vector3 left=world.Offset(up,r,Quaternion.AngleAxis(angle,up)*forward);
            Vector3 right=world.Offset(up,r,Quaternion.AngleAxis(-angle,up)*forward);
            Nest closed=Nest.Spawn(world.Gm,world.Planet,left,71), opening=Nest.Spawn(world.Gm,world.Planet,right,72);
            const float dt=1f/60;
            for(int i=0;i<300;i++) spider.SimStep(dt);
            Assert.GreaterOrEqual(spider.AttackCount,5);
            Assert.AreEqual(0,spider.Mover.TotalDistance,.0001);
            Assert.AreEqual(0,spider.Mover.RecoveryRelocationCount);
            int hits=spider.AttackCount; opening.Despawn();
            for(int i=0;i<120;i++)
            {
                Vector3 before=spider.Mover.LocalDirection; spider.SimStep(dt);
                Assert.GreaterOrEqual(NavTestTruth.SweptDistance(before,spider.Mover.LocalDirection,closed.LocalDirection,world.Planet.Radius),
                    closed.FootprintRadius+world.Config.nav.agentRadius+world.Config.nav.clearance-.0001);
            }
            Assert.Greater(spider.Mover.TotalDistance,1); Assert.Greater(spider.AttackCount,hits);
            Assert.AreEqual(0,spider.Mover.RecoveryRelocationCount);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SeedZeroHeadquartersWall_BlockedOriginalAndExposedMovingAttackers(bool moveAtContact)
        {
            world=TestWorld.Create(c=> { c.planet.rotationSpeedDeg=0; if (!moveAtContact) c.enemy.meleeRepositionDelay=0; },withHeadquarters:true);
            Building hq=world.Gm.Headquarters;
            Vector3 up=world.Planet.UpAt(hq.transform.position);
            Vector3 forward=Vector3.ProjectOnPlane(hq.transform.forward,up).normalized, right=Vector3.Cross(up,forward).normalized;
            Turret turret=world.SpawnTurret(world.Offset(up,25,forward));
            world.PowerUp(turret);
            // Seed 0, 7th iteration's real no-grant one-turret endpoint. Same radius, model,
            // collider and relative offsets as the two surviving attackers in the raw actor CSV.
            var enemies=new Enemy[2];
            Vector2[] offsets={new Vector2(.930f,-7.589f),new Vector2(.932f,-7.617f)};
            for(int i=0;i<enemies.Length;i++)
            {
                Vector3 direction=world.Offset(up,offsets[i].magnitude,right*offsets[i].x+forward*offsets[i].y);
                enemies[i]=Enemy.Spawn(world.Gm,EnemyKind.Spider,world.Planet,direction);
            }
            Physics.SyncTransforms(); Assert.AreEqual(1,turret.Efficiency,.001f);
            foreach(Transform muzzle in turret.Muzzles)
            {
                Vector3 line=enemies[0].TargetPosition-muzzle.position;
                Assert.IsTrue(Hitscan.Cast(new Ray(muzzle.position,line.normalized),line.magnitude,turret.transform,out RaycastHit hit));
                Assert.AreSame(hq,hit.collider.GetComponentInParent<Building>());
                Metric.Log($"[P8WALL] {muzzle.name} first={hit.collider.name} at={hit.distance:F3}/{line.magnitude:F3}m forwardError={Vector3.Angle(muzzle.forward,line):F3}deg power={turret.Efficiency:F3}");
            }
            Assert.IsNull(TargetSelector.SelectForDefense(turret,turret.MuzzleWorldPosition,turret.TargetMode));
            Collider wall=hq.GetComponent<Collider>(); wall.enabled=false;
            try { Assert.IsNotNull(TargetSelector.SelectForDefense(turret,turret.MuzzleWorldPosition,turret.TargetMode),"same geometry with only the HQ blocker removed"); }
            finally { wall.enabled=true; }
            int firstDamageTick=-1, alive=2;
            float minClear=float.PositiveInfinity; const float dt=1f/60;
            for(int tick=0;tick<3600&&alive>0;tick++)
            {
                foreach(Enemy enemy in enemies)
                {
                    if(!enemy.IsAlive) continue;
                    Vector3 previous=enemy.Mover.LocalDirection;
                    enemy.SimStep(dt);
                    float required=hq.FootprintRadius+world.Config.nav.agentRadius+world.Config.nav.clearance;
                    float nearest=(float)NavTestTruth.SweptDistance(previous,enemy.Mover.LocalDirection,up,world.Planet.Radius);
                    minClear=Mathf.Min(minClear,nearest-required);
                    Assert.GreaterOrEqual(nearest,required-.0001f,"ordinary walking maintains the HQ footprint and the original clearance");
                }
                int prior=turret.ShotsFired;
                turret.Tick(dt);
                if(firstDamageTick<0 && turret.ShotsFired>prior)
                {
                    firstDamageTick=tick; var target=turret.CurrentTarget;
                    Assert.IsTrue(TargetSelector.HasLineOfFire(target,turret.Muzzles[prior%turret.Muzzles.Count].position,turret.transform),"first damage is from an exposed, actual muzzle");
                }
                alive=(enemies[0].IsAlive?1:0)+(enemies[1].IsAlive?1:0);
            }
            Assert.Less(hq.HitPoints,hq.MaxHitPoints);
            Assert.Greater(enemies[0].AttackCount+enemies[1].AttackCount,0);
            if(moveAtContact)
            {
                Assert.AreEqual(0,alive); Assert.GreaterOrEqual(firstDamageTick*dt,world.Config.enemy.meleeRepositionDelay);
                Assert.AreEqual((int)(2*world.Config.enemy.Get(EnemyKind.Spider).hitPoints/5),turret.ShotsFired,"two spiders (11차 2단계: 750 HP each, was 300) actually took all 5-point hits");
            }
            else { Assert.AreEqual(2,alive); Assert.AreEqual(0,turret.ShotsFired); }
            Metric.Log($"[P8WALL] relocate={moveAtContact} firstShot={firstDamageTick*dt:F3}s shots={turret.ShotsFired} alive={alive} HQ={hq.HitPoints:F3} minExcessClearance={minClear:F4}m attacks={enemies[0].AttackCount+enemies[1].AttackCount}");
        }
    }
}
