import net.minecraft.nbt.*;
import net.p3pp3rf1y.sophisticatedbackpacks.backpack.BackpackStorage;
import java.nio.file.*;
// Independent 1.21.1 reader. Uses the installed game's NBT and the mod's own storage loader.
class CompareBackpack {
    static CompoundTag read(Path root, String relative) throws Exception {
        return NbtIo.readCompressed(root.resolve(relative), NbtAccounter.unlimitedHeap()).getCompound("Data");
    }
    static CompoundTag find(Path dir) throws Exception {
        CompoundTag player = read(dir, "level.dat").getCompound("Player");
        ListTag slots = player.getCompound("neoforge:attachments").getCompound("curios:inventory").getList("Curios", 10);
        for (int i=0;i<slots.size();i++) {
            var slot=slots.getCompound(i);
            if (!"back".equals(slot.getString("Identifier"))) continue;
            var item=slot.getCompound("StacksHandler").getCompound("Stacks").getList("Items",10).getCompound(0);
            var uuid=item.getCompound("components").getUUID("sophisticatedcore:storage_uuid");
            var data=NbtIo.readCompressed(dir.resolve("data/sophisticatedbackpacks.dat"),NbtAccounter.unlimitedHeap()).getCompound("data");
            // This version's load method reads its two NBT lists without consulting the registry provider.
            var contents=BackpackStorage.load(data,null).getOrCreateBackpackContents(uuid);
            var items=contents.getCompound("inventory").getList("Items",10);
            int count=0;
            for(int j=0;j<items.size();j++) count+=items.getCompound(j).getInt("count");
            System.out.println("backpack="+item.getString("id")+" slots="+items.size()+" count="+count);
            if (items.isEmpty()) throw new AssertionError("empty bag");
            return contents;
        }
        throw new AssertionError("no Curios back slot");
    }
    public static void main(String[] args) throws Exception {
        var before=find(Path.of(args[0])); var after=find(Path.of(args[1]));
        if (!before.equals(after)) throw new AssertionError("storage is not equal");
        System.out.println("VERIFIED: full contents are equal");
    }
}
