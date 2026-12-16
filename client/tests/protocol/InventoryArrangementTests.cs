using Endless.Apple.World;
internal static class InventoryArrangementTests
{
    public static int Run()
    {
        var checks=0;void Check(bool value,string reason){if(!value)throw new Exception("Inventory arrangement: "+reason);checks++;}
        var sizes=new (int Width,int Height)[]{(2,3),(1,1),(1,1),(1,2)};
        var original=InventoryArrangement.Place(sizes,6,new Dictionary<int,(int,int)>());
        Check(original.SequenceEqual(InventoryLayout.Pack(sizes,6)),"first layout preserves original footprint packing");
        var moved=InventoryArrangement.Move(original,0,3,4,6)!;
        Check(moved.Single(p=>p.Index==0) is {X:3,Y:4,Width:2,Height:3},"multi-cell item can move into empty rows");
        var saved=moved.ToDictionary(p=>p.Index,p=>(p.X,p.Y));
        Check(InventoryArrangement.Place(sizes,6,saved).SequenceEqual(moved),"ordinary refresh preserves all preferred positions");
        var swap=InventoryArrangement.Move(original,1,original[2].X,original[2].Y,6)!;
        Check(swap[1].X==original[2].X && swap[2].X==original[1].X && swap[0]==original[0],"occupied compatible cells swap without moving neighbors");
        Check(InventoryArrangement.Move(original,0,2,0,6) is null,"a large item cannot displace multiple overlapping stacks");
        Check(InventoryArrangement.Move(original,0,5,0,6) is null && InventoryArrangement.Move(original,0,-1,0,6) is null,"out-of-grid drop cancels");
        Check(InventoryArrangement.Move(original,0,0,InventoryArrangement.MaximumRows,6) is null,"local grid growth remains bounded");
        Check(original.SequenceEqual(InventoryLayout.Pack(sizes,6)),"failed drops never mutate the original layout");
        var resized=InventoryArrangement.Place(sizes,2,saved);
        Check(resized.All(p=>p.X>=0 && p.X+p.Width<=2),"narrower grid repairs invalid saved cells");
        Check(resized.SelectMany(p=>Enumerable.Range(p.Y,p.Height).SelectMany(y=>Enumerable.Range(p.X,p.Width).Select(x=>(x,y)))).Distinct().Count()==sizes.Sum(p=>p.Width*p.Height),"resize preserves every footprint without overlap");
        var overlap=new Dictionary<int,(int,int)>{{0,(0,0)},{1,(0,0)}};
        Check(InventoryArrangement.Place(sizes,6,overlap).Count==sizes.Length,"conflicting saved positions cannot lose an item");
        Check(InventoryArrangement.Move(original,0,int.MaxValue,int.MaxValue,6) is null,"overflowing coordinates cannot bypass bounds");
        Check(InventoryArrangement.Place(sizes,6,new Dictionary<int,(int,int)>{{0,(int.MaxValue,int.MaxValue)}}).SequenceEqual(original),"invalid saved coordinates fall back to normal packing");
        var dense=Enumerable.Repeat((Width:2,Height:4),1024).ToArray();
        var repaired=InventoryArrangement.Place(dense,2,new Dictionary<int,(int,int)>{{0,(0,1)}});
        Check(repaired.Count==1024 && repaired[0].Y==0 && repaired[^1].Y+repaired[^1].Height==InventoryArrangement.MaximumRows,"full fragmented bag safely repacks instead of losing a stack or exceeding the grid");
        var pages=new InventoryPages();
        Endless.Apple.Protocol.ItemDescriptor Descriptor(int variant)=>Endless.Apple.Protocol.ItemDescriptor.Parse([2,254,(byte)(variant+1),1,1,1,1,1,1,1]);
        var one=Descriptor(0);var two=Descriptor(1);var newcomer=Descriptor(2);
        pages.Reconcile([one,two]);Check(pages.PageOf(one)==0 && pages.Move(one,2) && pages.PageOf(two)==0,"exact descriptors can occupy separate local pages");
        pages.Reconcile([Endless.Apple.Protocol.ItemDescriptor.Parse(one.ToArray()),two,newcomer]);Check(pages.PageOf(one)==2 && pages.PageOf(newcomer)==0,"refresh retains assigned pages and new stacks start on page one");
        Check(!pages.Move(one,3) && !pages.Move(one,-1) && !pages.Move(Descriptor(3),1) && pages.PageOf(one)==2,"invalid or absent moves cannot change assignments");
        pages.Reconcile([two,newcomer]);pages.Reconcile([one,two,newcomer]);Check(pages.PageOf(one)==0,"removed identities are pruned before a later reacquisition");
        return checks;
    }
}
