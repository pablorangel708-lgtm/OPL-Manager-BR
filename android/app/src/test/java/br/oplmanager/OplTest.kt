package br.oplmanager

import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Test
import java.io.ByteArrayInputStream
import java.io.ByteArrayOutputStream

class OplTest {
    // Mesmos valores de referência dos testes da versão Windows.
    @Test
    fun crcIgualAoDoOpl() {
        assertEquals(0, Opl.crc32(""))
        assertEquals(0x935FAD90.toInt(), Opl.crc32("A"))
        assertEquals(0x1C9B6AE0, Opl.crc32("Test Game"))
        assertEquals(0xBA7BEEF8.toInt(), Opl.crc32("God of War II"))
        assertEquals("ul.1C9B6AE0.SLUS_200.02.00", Opl.partName("Test Game", "SLUS_200.02", 0))
    }

    @Test
    fun ulCfgIdaEVolta() {
        val entry = Opl.makeEntry("Test Game", "SLUS_200.02", 3, false)
        val read = Opl.parseUlCfg(entry.raw).single()
        assertEquals("Test Game", read.name)
        assertEquals("SLUS_200.02", read.gameId)
        assertEquals(3, read.parts)
        assertFalse(read.cd)
    }

    @Test
    fun nomeSemAcentos() {
        assertEquals("Acao Final", Opl.sanitize("Ação: Final?"))
    }

    @Test
    fun leIdDaIso() {
        val data = ByteArray(25 * 2048)
        val pvd = 16 * 2048
        data[pvd] = 1
        "CD001".toByteArray().copyInto(data, pvd + 1)
        data[pvd + 80] = 25
        data[pvd + 158] = 18
        data[pvd + 167] = 8 // 2048 em little-endian
        val content = "BOOT2 = cdrom0:\\SLUS_200.02;1\r\n".toByteArray()
        val record = 18 * 2048
        data[record] = 46
        data[record + 2] = 19
        data[record + 10] = content.size.toByte()
        data[record + 32] = 12
        "SYSTEM.CNF;1".toByteArray().copyInto(data, record + 33)
        content.copyInto(data, 19 * 2048)

        val info = Opl.readIso(data.size.toLong()) { offset, count ->
            data.copyOfRange(offset.toInt(), offset.toInt() + count)
        }
        assertEquals("SLUS_200.02", info.gameId)
        assertFalse(info.truncated)
    }

    @Test
    fun divideSemPerderBytes() {
        val original = ByteArray(50_000) { (it % 251).toByte() }
        val parts = mutableListOf<ByteArrayOutputStream>()
        val hash = Opl.copyParts(
            ByteArrayInputStream(original), original.size.toLong(), 20_000,
            { ByteArrayOutputStream().also { parts.add(it) } }, {}, {}
        )
        assertEquals(3, parts.size)
        assertArrayEquals(original, parts.fold(ByteArray(0)) { all, part -> all + part.toByteArray() })
        assertArrayEquals(hash, Opl.sha256(parts.map { part -> { ByteArrayInputStream(part.toByteArray()) } }, {}, {}))
    }
}
