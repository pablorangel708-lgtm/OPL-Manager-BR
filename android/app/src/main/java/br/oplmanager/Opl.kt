package br.oplmanager

import java.io.IOException
import java.io.InputStream
import java.io.OutputStream
import java.security.MessageDigest
import java.text.Normalizer
import java.util.Locale

/** Um registro de 64 bytes do ul.cfg. */
class UlEntry(val name: String, val gameId: String, val parts: Int, val cd: Boolean, val raw: ByteArray)

class IsoInfo(val gameId: String?, val cd: Boolean, val truncated: Boolean)

/** Regras do Open PS2 Loader, sem dependência do Android (testáveis no GitHub Actions). */
object Opl {
    const val PART_SIZE = 1L shl 30
    const val FAT32_LIMIT = 0xFFFFFFFFL
    const val MAX_TITLE = 32
    private const val SECTOR = 2048
    val FOLDERS = listOf("DVD", "CD", "ART", "CFG", "CHT", "VMC", "THM", "APPS")

    private val table = IntArray(256)
    private val seed: Int = run {
        var crc = 0
        for (i in 0 until 256) {
            crc = i shl 24
            repeat(8) { crc = if (crc < 0) crc shl 1 else (crc shl 1) xor 0x04C11DB7 }
            table[255 - i] = crc
        }
        crc
    }

    /** CRC do USBExtreme. O byte zero final entra na conta. */
    fun crc32(name: String): Int {
        var crc = seed
        for (byte in (name + "\u0000").toByteArray(Charsets.US_ASCII)) {
            crc = table[(byte.toInt() and 0xFF) xor (crc ushr 24)] xor (crc shl 8)
        }
        return crc
    }

    fun isValidId(id: String) = Regex("[A-Z]{4}_\\d{3}\\.\\d{2}").matches(id)

    fun sanitize(title: String): String {
        val clean = Normalizer.normalize(title, Normalizer.Form.NFD)
            .filter { it.code in 32..126 && it !in "\\/:*?\"<>|" }
            .trim().take(MAX_TITLE).trim()
        return clean.ifEmpty { "JOGO" }
    }

    fun partName(name: String, gameId: String, part: Int): String =
        String.format(Locale.US, "ul.%08X.%s.%02d", crc32(name), gameId, part)

    fun partCount(size: Long, partSize: Long = PART_SIZE): Int = ((size + partSize - 1) / partSize).toInt()

    fun makeEntry(name: String, gameId: String, parts: Int, cd: Boolean): UlEntry {
        val raw = ByteArray(64)
        name.toByteArray(Charsets.US_ASCII).let { it.copyInto(raw, 0, 0, minOf(it.size, 32)) }
        "ul.$gameId".toByteArray(Charsets.US_ASCII).let { it.copyInto(raw, 32, 0, minOf(it.size, 15)) }
        raw[47] = parts.toByte()
        raw[48] = if (cd) 0x12 else 0x14
        raw[53] = 0x08
        return UlEntry(name, gameId, parts, cd, raw)
    }

    fun parseUlCfg(bytes: ByteArray): List<UlEntry> {
        if (bytes.size % 64 != 0) throw IOException("O ul.cfg está danificado. Nada foi alterado.")
        return (bytes.indices step 64).map { offset ->
            val raw = bytes.copyOfRange(offset, offset + 64)
            UlEntry(
                text(raw, 0, 32), text(raw, 32, 15).removePrefix("ul."),
                raw[47].toInt() and 0xFF, raw[48].toInt() == 0x12, raw
            )
        }
    }

    private fun text(raw: ByteArray, offset: Int, length: Int): String {
        var end = offset
        while (end < offset + length && raw[end].toInt() != 0) end++
        return String(raw, offset, end - offset, Charsets.US_ASCII)
    }

    /** Lê uma ISO 9660. [read] devolve exatamente `count` bytes a partir de `offset`. */
    fun readIso(size: Long, read: (offset: Long, count: Int) -> ByteArray): IsoInfo {
        val invalid = "Não é uma ISO válida. Arquivos BIN/CUE precisam ser convertidos para ISO."
        fun at(offset: Long, count: Int): ByteArray {
            if (offset < 0 || offset + count > size) throw IOException(invalid)
            return read(offset, count)
        }

        val descriptor = at(16L * SECTOR, SECTOR)
        if (descriptor[0].toInt() != 1 || String(descriptor, 1, 5, Charsets.US_ASCII) != "CD001") {
            throw IOException(invalid)
        }
        val volume = u32(descriptor, 80) * SECTOR
        val root = at(u32(descriptor, 158) * SECTOR, minOf(u32(descriptor, 166), 1L shl 20).toInt())

        var gameId: String? = null
        var i = 0
        while (i + 33 < root.size) {
            val length = root[i].toInt() and 0xFF
            if (length == 0) {
                i = (i / SECTOR + 1) * SECTOR
                continue
            }
            val nameLength = root[i + 32].toInt() and 0xFF
            if (i + 33 + nameLength > root.size) break
            if (String(root, i + 33, nameLength, Charsets.US_ASCII).equals("SYSTEM.CNF;1", true)) {
                val cnf = at(u32(root, i + 2) * SECTOR, minOf(u32(root, i + 10), 4096L).toInt())
                gameId = Regex("BOOT2\\s*=.*?([A-Z]{4}_\\d{3}\\.\\d{2})", RegexOption.IGNORE_CASE)
                    .find(String(cnf, Charsets.US_ASCII))?.groupValues?.get(1)?.uppercase(Locale.US)
                break
            }
            i += length
        }

        var udf = false
        var sector = 16L
        while (!udf && sector < 32 && (sector + 1) * SECTOR <= size) {
            val mark = String(read(sector * SECTOR + 1, 5), Charsets.US_ASCII)
            udf = mark == "NSR02" || mark == "NSR03"
            sector++
        }
        return IsoInfo(gameId, !(size > 750_000_000 || udf), volume > size)
    }

    private fun u32(bytes: ByteArray, offset: Int): Long =
        (0..3).fold(0L) { total, i -> total or ((bytes[offset + i].toLong() and 0xFF) shl (8 * i)) }

    /** Copia [total] bytes em partes e devolve o SHA-256 do que foi lido da origem. */
    fun copyParts(
        input: InputStream,
        total: Long,
        partSize: Long,
        open: (part: Int) -> OutputStream,
        onProgress: (done: Long) -> Unit,
        checkCancel: () -> Unit
    ): ByteArray {
        val digest = MessageDigest.getInstance("SHA-256")
        val buffer = ByteArray(1 shl 20)
        var done = 0L
        var part = 0
        while (done < total) {
            open(part++).use { output ->
                var left = minOf(partSize, total - done)
                while (left > 0) {
                    checkCancel()
                    val count = input.read(buffer, 0, minOf(left, buffer.size.toLong()).toInt())
                    if (count < 0) throw IOException("O arquivo de origem terminou antes do esperado.")
                    output.write(buffer, 0, count)
                    digest.update(buffer, 0, count)
                    left -= count
                    done += count
                    onProgress(done)
                }
            }
        }
        return digest.digest()
    }

    fun sha256(
        parts: List<() -> InputStream>,
        onProgress: (done: Long) -> Unit,
        checkCancel: () -> Unit
    ): ByteArray {
        val digest = MessageDigest.getInstance("SHA-256")
        val buffer = ByteArray(1 shl 20)
        var done = 0L
        for (open in parts) {
            open().use { input ->
                while (true) {
                    checkCancel()
                    val count = input.read(buffer)
                    if (count < 0) break
                    digest.update(buffer, 0, count)
                    done += count
                    onProgress(done)
                }
            }
        }
        return digest.digest()
    }
}
