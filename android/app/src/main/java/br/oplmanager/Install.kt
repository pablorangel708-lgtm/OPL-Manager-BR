package br.oplmanager

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.Service
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.net.Uri
import android.os.Build
import android.os.IBinder
import android.os.PowerManager
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.ensureActive
import kotlinx.coroutines.launch
import java.io.FileInputStream
import java.io.IOException

class Request(
    val drive: Uri,
    val source: Uri,
    val gameId: String,
    val title: String,
    val cd: Boolean,
    val useUl: Boolean,
    val verify: Boolean
)

/** Estado da instalação em andamento, observado pela tela. */
object InstallJob {
    var running by mutableStateOf(false)
        private set
    var progress by mutableFloatStateOf(0f)
        private set
    var message by mutableStateOf("")

    private var pending: Request? = null
    private var job: Job? = null
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)

    fun start(context: Context, request: Request) {
        if (running) return
        running = true
        progress = 0f
        message = "Preparando..."
        pending = request
        try {
            context.startForegroundService(Intent(context, CopyService::class.java))
        } catch (e: RuntimeException) {
            running = false
            message = "Não foi possível iniciar: ${e.message}"
        }
    }

    fun cancel() {
        job?.cancel()
    }

    fun run(context: Context, onFinished: () -> Unit) {
        val request = pending ?: return onFinished()
        pending = null
        job = scope.launch {
            val lock = context.getSystemService(PowerManager::class.java)
                .newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "oplmanager:copia")
            lock.acquire(3 * 60 * 60 * 1000L)
            val active = coroutineContext
            try {
                install(context, request) { active.ensureActive() }
                progress = 1f
                message = (if (request.verify) "Concluído e verificado." else "Concluído sem verificação.") +
                    " Ejete o pendrive nas notificações antes de retirar."
            } catch (e: CancellationException) {
                progress = 0f
                message = "Cancelado. Os arquivos incompletos foram removidos."
            } catch (e: Exception) {
                progress = 0f
                message = "Falha: ${e.message}"
            } finally {
                if (lock.isHeld) lock.release()
                running = false
                onFinished()
            }
        }
    }

    /** Copia para arquivos temporários e só renomeia depois de conferir. O original é apenas lido. */
    private fun install(context: Context, request: Request, checkCancel: () -> Unit) {
        val drive = Pendrive(context, request.drive)
        if (!Opl.isValidId(request.gameId)) throw IOException("ID inválido. Use o formato SLUS_123.45.")
        val title = Opl.sanitize(request.title)
        val descriptor = context.contentResolver.openFileDescriptor(request.source, "r")
            ?: throw IOException("Não foi possível abrir a ISO.")

        descriptor.use { file ->
            val size = file.statSize
            if (size <= 0) throw IOException("Baixe a ISO para o celular antes de instalar.")
            drive.space()?.let { if (it.free < size) throw IOException("Espaço insuficiente no pendrive.") }

            val entries = if (request.useUl) drive.ulEntries() else emptyList()
            val folder: String
            val names: List<String>
            val partSize: Long
            if (request.useUl) {
                if (entries.any { it.gameId == request.gameId }) throw IOException("Este ID já está no ul.cfg.")
                folder = drive.rootId
                partSize = Opl.PART_SIZE
                names = (0 until Opl.partCount(size)).map { Opl.partName(title, request.gameId, it) }
                if (names.size > 99) throw IOException("Arquivo grande demais.")
            } else {
                if (size > Opl.FAT32_LIMIT) throw IOException("Arquivos acima de 4 GB precisam do formato USBExtreme.")
                folder = drive.folder(if (request.cd) "CD" else "DVD")
                partSize = size
                names = listOf("${request.gameId}.$title.iso")
            }

            val existing = drive.list(folder).map { it.name.lowercase() }.toSet()
            val conflict = names.firstOrNull { it.lowercase() in existing || "$it.parcial".lowercase() in existing }
            if (conflict != null) throw IOException("Já existe no pendrive: $conflict (ou uma cópia incompleta).")

            val created = mutableListOf<String>()
            var done = false
            val share = if (request.verify) 0.5f else 1f
            try {
                val original = FileInputStream(file.fileDescriptor).use { input ->
                    Opl.copyParts(input, size, partSize, { part ->
                        val id = drive.create(folder, names[part] + ".parcial")
                        created.add(id)
                        drive.output(id)
                    }, { copied ->
                        progress = share * copied / size
                        message = "Copiando: ${(progress * 100).toInt()}%"
                    }, checkCancel)
                }
                if (request.verify) {
                    val copy = Opl.sha256(created.map { id -> { drive.input(id) } }, { read ->
                        progress = 0.5f + 0.5f * read / size
                        message = "Verificando: ${(progress * 100).toInt()}%"
                    }, checkCancel)
                    if (!original.contentEquals(copy)) throw IOException("A cópia é diferente do original.")
                }
                checkCancel()
                created.indices.forEach { created[it] = drive.rename(created[it], names[it]) }
                if (request.useUl) {
                    drive.writeUlCfg(entries + Opl.makeEntry(title, request.gameId, names.size, request.cd))
                }
                done = true
            } finally {
                if (!done) created.forEach { drive.delete(it) }
            }
        }
    }
}

/** Mantém a cópia ativa mesmo com o aplicativo em segundo plano. */
class CopyService : Service() {
    override fun onBind(intent: Intent?): IBinder? = null

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        val channel = NotificationChannel("copia", "Cópia de jogos", NotificationManager.IMPORTANCE_LOW)
        getSystemService(NotificationManager::class.java).createNotificationChannel(channel)
        val notification = Notification.Builder(this, "copia")
            .setSmallIcon(R.drawable.ic_launcher)
            .setContentTitle("OPL Manager BR")
            .setContentText("Instalando jogo no pendrive")
            .setOngoing(true)
            .build()
        if (Build.VERSION.SDK_INT >= 29) {
            startForeground(1, notification, ServiceInfo.FOREGROUND_SERVICE_TYPE_DATA_SYNC)
        } else {
            startForeground(1, notification)
        }
        InstallJob.run(applicationContext) { stopSelf() }
        return START_NOT_STICKY
    }
}
