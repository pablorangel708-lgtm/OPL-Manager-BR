package br.oplmanager

import android.content.Context
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.net.Uri
import android.os.Build
import android.os.ParcelFileDescriptor
import android.os.StatFs
import android.os.storage.StorageManager
import android.provider.DocumentsContract
import android.provider.DocumentsContract.Document
import java.io.File
import java.io.FileInputStream
import java.io.IOException
import java.io.InputStream
import java.io.OutputStream
import java.nio.ByteBuffer

class Item(val name: String, val id: String, val size: Long, val isDir: Boolean)

class Installed(
    val title: String,
    val gameId: String?,
    val where: String,
    val size: Long,
    val status: String,
    val coverId: String?
)

class Space(val free: Long, val total: Long)

/** Lê os dados de uma ISO a partir de um descritor de arquivo com acesso aleatório. */
fun readIso(descriptor: ParcelFileDescriptor): IsoInfo {
    val channel = FileInputStream(descriptor.fileDescriptor).channel
    return Opl.readIso(channel.size()) { offset, count ->
        val buffer = ByteBuffer.allocate(count)
        while (buffer.hasRemaining()) {
            if (channel.read(buffer, offset + buffer.position()) < 0) throw IOException("Arquivo incompleto.")
        }
        buffer.array()
    }
}

/** Acesso ao pendrive pela permissão de pasta do Android. */
class Pendrive(private val context: Context, val tree: Uri) {
    private val resolver = context.contentResolver
    val rootId: String = DocumentsContract.getTreeDocumentId(tree)
    private val volumeId = rootId.substringBefore(':')
    val isInternal = volumeId == "primary"
    val isRoot = rootId.substringAfter(':', "").isEmpty()

    private fun uri(id: String): Uri = DocumentsContract.buildDocumentUriUsingTree(tree, id)

    fun list(parent: String): List<Item> {
        val children = DocumentsContract.buildChildDocumentsUriUsingTree(tree, parent)
        val columns = arrayOf(
            Document.COLUMN_DOCUMENT_ID, Document.COLUMN_DISPLAY_NAME,
            Document.COLUMN_SIZE, Document.COLUMN_MIME_TYPE
        )
        val cursor = resolver.query(children, columns, null, null, null)
            ?: throw IOException("Pendrive inacessível.")
        return cursor.use {
            buildList {
                while (it.moveToNext()) {
                    add(Item(it.getString(1), it.getString(0), it.getLong(2), it.getString(3) == Document.MIME_TYPE_DIR))
                }
            }
        }
    }

    fun find(parent: String, name: String): Item? = list(parent).firstOrNull { it.name.equals(name, true) }

    fun create(parent: String, name: String, mime: String = "application/octet-stream"): String {
        val created = DocumentsContract.createDocument(resolver, uri(parent), mime, name)
            ?: throw IOException("Não foi possível criar $name.")
        return DocumentsContract.getDocumentId(created)
    }

    fun folder(name: String): String = find(rootId, name)?.id ?: create(rootId, name, Document.MIME_TYPE_DIR)

    fun input(id: String): InputStream = resolver.openInputStream(uri(id)) ?: throw IOException("Falha ao ler.")

    fun output(id: String): OutputStream =
        resolver.openOutputStream(uri(id), "wt") ?: throw IOException("Falha ao gravar.")

    fun delete(id: String) {
        runCatching { DocumentsContract.deleteDocument(resolver, uri(id)) }
    }

    fun rename(id: String, name: String): String {
        val renamed = DocumentsContract.renameDocument(resolver, uri(id), name) ?: return id
        return DocumentsContract.getDocumentId(renamed)
    }

    fun prepare() = Opl.FOLDERS.forEach { folder(it) }

    /** Espaço livre; nulo quando o Android não informa. */
    fun space(): Space? = runCatching {
        val manager = context.getSystemService(StorageManager::class.java)
        val directory: File? = if (isInternal) {
            context.filesDir
        } else if (Build.VERSION.SDK_INT >= 30) {
            manager.storageVolumes.firstOrNull { it.uuid.equals(volumeId, true) }?.directory
        } else {
            File("/storage/$volumeId")
        }
        directory?.let { StatFs(it.path) }?.let { Space(it.availableBytes, it.totalBytes) }
    }.getOrNull()

    fun ulEntries(): List<UlEntry> {
        val file = find(rootId, "ul.cfg") ?: return emptyList()
        return Opl.parseUlCfg(input(file.id).use { it.readBytes() })
    }

    /** Regrava o ul.cfg, guardando a versão anterior em ul.cfg.bak. */
    fun writeUlCfg(entries: List<UlEntry>) {
        val current = find(rootId, "ul.cfg")
        if (current != null) {
            val previous = input(current.id).use { it.readBytes() }
            val backup = find(rootId, "ul.cfg.bak")?.id ?: create(rootId, "ul.cfg.bak")
            output(backup).use { it.write(previous) }
        }
        val target = current?.id ?: create(rootId, "ul.cfg")
        output(target).use { stream -> entries.forEach { stream.write(it.raw) } }
    }

    fun games(): List<Installed> {
        val root = list(rootId)
        val art = root.firstOrNull { it.isDir && it.name.equals("ART", true) }?.let { list(it.id) }.orEmpty()
        fun cover(id: String?): String? = id?.let { game ->
            art.firstOrNull { it.name.equals("${game}_COV.jpg", true) || it.name.equals("${game}_COV.png", true) }?.id
        }

        val result = mutableListOf<Installed>()
        val prefix = Regex("^([A-Z]{4}_\\d{3}\\.\\d{2})\\.", RegexOption.IGNORE_CASE)
        for (folderName in listOf("DVD", "CD")) {
            val folder = root.firstOrNull { it.isDir && it.name.equals(folderName, true) } ?: continue
            for (file in list(folder.id).filter { !it.isDir && it.name.endsWith(".iso", true) }) {
                val name = file.name.dropLast(4)
                val gameId = prefix.find(name)?.groupValues?.get(1)?.uppercase() ?: runCatching {
                    resolver.openFileDescriptor(uri(file.id), "r")?.use { readIso(it).gameId }
                }.getOrNull()
                result.add(Installed(name.replace(prefix, ""), gameId, folderName, file.size, "ISO", cover(gameId)))
            }
        }
        for (entry in ulEntries()) {
            val parts = (0 until entry.parts).map { i ->
                root.firstOrNull { it.name.equals(Opl.partName(entry.name, entry.gameId, i), true) }
            }
            val missing = parts.count { it == null }
            val status = if (missing == 0) "${entry.parts} parte(s)" else "INCOMPLETO: faltam $missing parte(s)"
            result.add(
                Installed(entry.name, entry.gameId, "USBExtreme", parts.sumOf { it?.size ?: 0L }, status, cover(entry.gameId))
            )
        }
        return result.sortedBy { it.title.lowercase() }
    }

    fun cover(id: String): Bitmap? = runCatching { input(id).use { BitmapFactory.decodeStream(it) } }.getOrNull()

    /** Grava ART/ID_COV.jpg em 140x200. */
    fun saveCover(gameId: String, source: Uri) {
        val bounds = BitmapFactory.Options().apply { inJustDecodeBounds = true }
        resolver.openInputStream(source)?.use { BitmapFactory.decodeStream(it, null, bounds) }
        var sample = 1
        while (bounds.outWidth / (sample * 2) >= 280 && bounds.outHeight / (sample * 2) >= 400) sample *= 2
        val options = BitmapFactory.Options().apply { inSampleSize = sample }
        val image = resolver.openInputStream(source)?.use { BitmapFactory.decodeStream(it, null, options) }
            ?: throw IOException("Não foi possível abrir a imagem.")

        val art = folder("ART")
        val name = "${gameId}_COV.jpg"
        val target = find(art, name)?.id ?: create(art, name, "image/jpeg")
        output(target).use { Bitmap.createScaledBitmap(image, 140, 200, true).compress(Bitmap.CompressFormat.JPEG, 92, it) }
    }
}
