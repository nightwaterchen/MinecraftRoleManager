package com.housebridge.core;

import com.housebridge.HouseBridge;
import net.minecraft.core.registries.Registries;
import net.minecraft.nbt.CompoundTag;
import net.minecraft.nbt.NbtIo;
import net.minecraft.server.MinecraftServer;
import net.minecraft.server.level.ServerLevel;
import net.minecraft.world.level.levelgen.structure.templatesystem.StructureTemplate;
import net.minecraft.world.level.storage.LevelResource;

import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.nio.file.Files;
import java.nio.file.Path;
import java.nio.file.StandardCopyOption;
import java.time.LocalDateTime;
import java.time.format.DateTimeFormatter;
import java.util.Locale;
import java.util.UUID;
import java.util.concurrent.ThreadLocalRandom;
import java.util.regex.Pattern;

/**
 * Structure files in {@code <world>/generated/housebridge/structures/<name>.nbt} (GZip NBT),
 * the same folder the backend's house-import writes and StructureTemplateManager reads.
 */
public final class StructureFiles {
    public static final String NAMESPACE = HouseBridge.MODID;
    private static final DateTimeFormatter STAMP = DateTimeFormatter.ofPattern("yyyyMMddHHmmss", Locale.ROOT);
    private static final Pattern NAME = Pattern.compile("[a-z0-9_]{1,128}");

    private StructureFiles() {
    }

    public static Path directory(MinecraftServer server) {
        return server.getWorldPath(LevelResource.GENERATED_DIR).resolve(NAMESPACE).resolve("structures");
    }

    /** e.g. selection_20261014153000_042137 */
    public static String newName(String prefix) {
        return prefix + "_" + LocalDateTime.now().format(STAMP) + "_"
                + String.format(Locale.ROOT, "%06d", ThreadLocalRandom.current().nextInt(1_000_000));
    }

    /** e.g. capsule_0f3c…(32 hex)_2: the house packed back up by retract number {@code n} of expansion {@code id}. */
    public static String capsuleName(UUID id, int n) {
        return "capsule_" + id.toString().replace("-", "") + "_" + n;
    }

    public static String id(String name) {
        return NAMESPACE + ":" + name;
    }

    public static Path file(MinecraftServer server, String name) {
        if (!NAME.matcher(name).matches()) {
            throw new HouseException("结构文件名无效：" + name);
        }
        return directory(server).resolve(name + ".nbt");
    }

    /** The file of an id such as housebridge:backup_..., refusing ids outside this mod's folder. */
    public static Path fileForId(MinecraftServer server, String id) {
        String prefix = NAMESPACE + ":";
        if (!id.startsWith(prefix)) {
            throw new HouseException("结构编号无效：" + id);
        }
        return file(server, id.substring(prefix.length()));
    }

    /** Writes through a temporary file so a half-written .nbt is never left for the backend to read. */
    public static void write(Path path, CompoundTag tag) {
        write(path, tag, false);
    }

    /**
     * Like {@link #write(Path, CompoundTag)}, but replaces a file of the same name. Only for names that nothing
     * can refer to yet, e.g. a capsule file left behind by a crash before the world was saved.
     */
    public static void overwrite(Path path, CompoundTag tag) {
        write(path, tag, true);
    }

    private static void write(Path path, CompoundTag tag, boolean replace) {
        Path temp = path.resolveSibling(path.getFileName() + ".tmp");
        try {
            Files.createDirectories(path.getParent());
            try (OutputStream out = Files.newOutputStream(temp)) {
                NbtIo.writeCompressed(tag, out);
            }
            // A rename within one folder; without replace it fails instead of overwriting a taken name.
            if (replace) {
                Files.move(temp, path, StandardCopyOption.REPLACE_EXISTING);
            } else {
                Files.move(temp, path);
            }
        } catch (IOException e) {
            deleteQuietly(temp);
            throw new HouseException("写入结构文件失败：" + e.getMessage(), e);
        }
    }

    public static CompoundTag read(Path path) {
        try (InputStream in = Files.newInputStream(path)) {
            return NbtIo.readCompressed(in);
        } catch (IOException e) {
            throw new HouseException("读取结构文件失败：" + e.getMessage(), e);
        }
    }

    /** Loads one of this mod's own files (same game version, so no data fixing is needed). */
    public static StructureTemplate readTemplate(ServerLevel level, Path path) {
        StructureTemplate template = new StructureTemplate();
        template.load(level.holderLookup(Registries.BLOCK), read(path));
        return template;
    }

    public static void delete(Path path) throws IOException {
        Files.deleteIfExists(path);
    }

    public static void deleteQuietly(Path path) {
        try {
            Files.deleteIfExists(path);
        } catch (IOException e) {
            HouseBridge.LOGGER.warn("Could not delete {}", path, e);
        }
    }
}
