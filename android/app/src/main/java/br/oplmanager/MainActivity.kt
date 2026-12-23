package br.oplmanager

import android.Manifest
import android.content.Context
import android.content.Intent
import android.graphics.Bitmap
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.provider.OpenableColumns
import android.text.format.Formatter
import androidx.activity.ComponentActivity
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.compose.setContent
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Add
import androidx.compose.material.icons.filled.Home
import androidx.compose.material.icons.filled.List
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.Card
import androidx.compose.material3.Checkbox
import androidx.compose.material3.FilterChip
import androidx.compose.material3.Icon
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.NavigationBar
import androidx.compose.material3.NavigationBarItem
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.darkColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

private val Muted = Color(0xFF9298A8)
private val Gradient = Brush.horizontalGradient(listOf(Color(0xFF3B82F6), Color(0xFF8B5CF6)))

class MainActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        // "aba" é usado pelo teste automático para abrir cada tela.
        val initial = intent.getIntExtra("aba", 0).coerceIn(0, 2)
        setContent {
            val colors = darkColorScheme(
                primary = Color(0xFF7C8CFF), onPrimary = Color(0xFF0F1014),
                secondaryContainer = Color(0xFF34306B), background = Color(0xFF0F1014),
                surface = Color(0xFF0F1014), surfaceContainer = Color(0xFF141519),
                surfaceContainerHighest = Color(0xFF1A1C22)
            )
            MaterialTheme(colorScheme = colors) { OplApp(initial) }
        }
    }
}

private fun savedDrive(context: Context): Uri? {
    val saved = context.getSharedPreferences("opl", Context.MODE_PRIVATE).getString("drive", null) ?: return null
    val uri = Uri.parse(saved)
    val allowed = context.contentResolver.persistedUriPermissions.any { it.uri == uri && it.isWritePermission }
    return if (allowed) uri else null
}

@Composable
private fun OplApp(initial: Int) {
    val context = LocalContext.current
    var tab by remember { mutableIntStateOf(initial) }
    var driveUri by remember { mutableStateOf(savedDrive(context)) }
    val drive = remember(driveUri) { driveUri?.let { Pendrive(context.applicationContext, it) } }
    val install = remember { InstallForm() }

    val pickDrive = rememberLauncherForActivityResult(ActivityResultContracts.OpenDocumentTree()) { uri ->
        if (uri != null) {
            context.contentResolver.takePersistableUriPermission(
                uri, Intent.FLAG_GRANT_READ_URI_PERMISSION or Intent.FLAG_GRANT_WRITE_URI_PERMISSION
            )
            context.getSharedPreferences("opl", Context.MODE_PRIVATE).edit().putString("drive", uri.toString()).apply()
            driveUri = uri
        }
    }

    Scaffold(
        bottomBar = {
            NavigationBar {
                val tabs = listOf(
                    "Pendrive" to Icons.Filled.Home,
                    "Jogos" to Icons.Filled.List,
                    "Instalar" to Icons.Filled.Add
                )
                tabs.forEachIndexed { index, (label, icon) ->
                    NavigationBarItem(
                        selected = tab == index,
                        onClick = { tab = index },
                        icon = { Icon(icon, contentDescription = null) },
                        label = { Text(label) }
                    )
                }
            }
        }
    ) { padding ->
        Column(Modifier.padding(padding).padding(horizontal = 16.dp).fillMaxSize()) {
            Spacer(Modifier.height(12.dp))
            Text("OPL Manager BR", fontSize = 24.sp, fontWeight = FontWeight.Bold)
            Box(Modifier.padding(top = 6.dp, bottom = 14.dp).width(72.dp).height(4.dp).background(Gradient))
            when (tab) {
                0 -> DriveScreen(drive) { pickDrive.launch(null) }
                1 -> GamesScreen(drive)
                else -> InstallScreen(drive, install)
            }
        }
    }
}

@Composable
private fun Panel(content: @Composable ColumnScope.() -> Unit) {
    Card(Modifier.fillMaxWidth().padding(bottom = 12.dp)) { Column(Modifier.padding(16.dp), content = content) }
}

@Composable
private fun Confirm(text: String, onYes: () -> Unit, onNo: () -> Unit) {
    AlertDialog(
        onDismissRequest = onNo,
        title = { Text("Confirmar") },
        text = { Text(text) },
        confirmButton = { TextButton(onClick = onYes) { Text("Sim") } },
        dismissButton = { TextButton(onClick = onNo) { Text("Não") } }
    )
}

@Composable
private fun DriveScreen(drive: Pendrive?, choose: () -> Unit) {
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    var space by remember(drive) { mutableStateOf<Space?>(null) }
    var status by remember(drive) { mutableStateOf("") }
    var asking by remember { mutableStateOf(false) }

    LaunchedEffect(drive) { space = withContext(Dispatchers.IO) { drive?.space() } }

    Column(Modifier.verticalScroll(rememberScrollState())) {
        Panel {
            if (drive == null) {
                Text("Nenhum pendrive escolhido", fontWeight = FontWeight.SemiBold)
                Text(
                    "Ligue o pendrive (FAT32) com o cabo OTG. Toque no botão, abra o pendrive no menu lateral, " +
                        "fique na raiz dele e toque em \"Usar esta pasta\".",
                    color = Muted
                )
            } else {
                Text(if (drive.isInternal) "Armazenamento interno" else "Pendrive escolhido", fontWeight = FontWeight.SemiBold)
                if (drive.isInternal) Text("Isto não é um pendrive. Serve apenas para testes.", color = Color(0xFFFBBF24))
                if (!drive.isRoot) Text("Atenção: escolha a raiz do pendrive, senão o OPL não acha os jogos.", color = Color(0xFFFBBF24))
                val current = space
                if (current == null) {
                    Text("Espaço livre não informado pelo Android.", color = Muted)
                } else {
                    Text("${Formatter.formatFileSize(context, current.free)} livres de ${Formatter.formatFileSize(context, current.total)}", color = Muted)
                    LinearProgressIndicator(
                        progress = { if (current.total > 0) 1f - current.free.toFloat() / current.total else 0f },
                        modifier = Modifier.fillMaxWidth().padding(top = 8.dp)
                    )
                }
            }
        }
        Button(onClick = choose, enabled = !InstallJob.running, modifier = Modifier.fillMaxWidth()) { Text("Escolher pendrive") }
        if (drive != null) {
            OutlinedButton(onClick = { asking = true }, enabled = !InstallJob.running, modifier = Modifier.fillMaxWidth()) {
                Text("Preparar para OPL")
            }
        }
        Text(status, color = Muted)
        Text("O aplicativo nunca formata o pendrive.", color = Muted, fontSize = 12.sp)
    }

    if (asking && drive != null) {
        Confirm("Criar as pastas ${Opl.FOLDERS.joinToString()}? Nada será apagado.", onYes = {
            asking = false
            scope.launch {
                status = withContext(Dispatchers.IO) {
                    runCatching { drive.prepare() }.fold({ "Pastas criadas." }, { "Falha: ${it.message}" })
                }
            }
        }, onNo = { asking = false })
    }
}

private class Row3(val game: Installed, val cover: Bitmap?)

@Composable
private fun GamesScreen(drive: Pendrive?) {
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    var rows by remember(drive) { mutableStateOf<List<Row3>?>(null) }
    var status by remember(drive) { mutableStateOf("") }
    var reload by remember { mutableIntStateOf(0) }
    var coverFor by remember { mutableStateOf<String?>(null) }
    var replace by remember { mutableStateOf<String?>(null) }

    val pickImage = rememberLauncherForActivityResult(ActivityResultContracts.OpenDocument()) { uri ->
        val id = coverFor
        if (uri != null && id != null && drive != null) {
            scope.launch {
                status = withContext(Dispatchers.IO) {
                    runCatching { drive.saveCover(id, uri) }.fold({ "Capa gravada." }, { "Falha: ${it.message}" })
                }
                reload++
            }
        }
    }

    LaunchedEffect(drive, reload, InstallJob.running) {
        if (drive == null || InstallJob.running) return@LaunchedEffect
        withContext(Dispatchers.IO) {
            runCatching { drive.games().map { game -> Row3(game, game.coverId?.let { drive.cover(it) }) } }
        }.fold({ rows = it }, { status = "Falha ao ler o pendrive: ${it.message}" })
    }

    val list = rows
    when {
        drive == null -> Text("Escolha o pendrive na aba Pendrive.", color = Muted)
        InstallJob.running -> Text("Aguarde o fim da instalação.", color = Muted)
        list == null -> Text(status.ifEmpty { "Lendo o pendrive..." }, color = Muted)
        else -> {
            Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                Text("${list.size} jogo(s)", color = Muted, modifier = Modifier.weight(1f))
                TextButton(onClick = { reload++ }) { Text("Atualizar") }
            }
            if (status.isNotEmpty()) Text(status, color = Muted)
            LazyColumn(verticalArrangement = Arrangement.spacedBy(10.dp)) {
                items(list) { row ->
                    Card(Modifier.fillMaxWidth()) {
                        Row(Modifier.padding(10.dp), verticalAlignment = Alignment.CenterVertically) {
                            val shape = Modifier.size(56.dp, 80.dp).clip(RoundedCornerShape(8.dp))
                            if (row.cover != null) {
                                Image(row.cover.asImageBitmap(), null, shape, contentScale = ContentScale.Crop)
                            } else {
                                Box(shape.background(Gradient), contentAlignment = Alignment.Center) {
                                    Text("PS2", fontWeight = FontWeight.Bold, color = Color.White)
                                }
                            }
                            Column(Modifier.padding(start = 12.dp).weight(1f)) {
                                Text(row.game.title, fontWeight = FontWeight.SemiBold)
                                Text(row.game.gameId ?: "ID desconhecido", color = Muted, fontSize = 12.sp)
                                Text(
                                    "${row.game.where} • ${Formatter.formatFileSize(context, row.game.size)} • ${row.game.status}",
                                    color = Muted, fontSize = 12.sp
                                )
                            }
                            val id = row.game.gameId
                            if (id != null) {
                                TextButton(onClick = {
                                    coverFor = id
                                    if (row.game.coverId != null) replace = id else pickImage.launch(arrayOf("image/*"))
                                }) { Text("Capa") }
                            }
                        }
                    }
                }
            }
        }
    }

    if (replace != null) {
        Confirm("Substituir a capa atual?", onYes = {
            replace = null
            pickImage.launch(arrayOf("image/*"))
        }, onNo = { replace = null })
    }
}

/** Campos da tela de instalação, mantidos ao trocar de aba. */
private class InstallForm {
    var source by mutableStateOf<Uri?>(null)
    var fileName by mutableStateOf("")
    var size by mutableStateOf(0L)
    var gameId by mutableStateOf("")
    var title by mutableStateOf("")
    var cd by mutableStateOf(false)
    var format by mutableIntStateOf(0)
    var verify by mutableStateOf(true)
    var error by mutableStateOf("")

    fun load(context: Context, uri: Uri): Result<IsoInfo> {
        var name = "jogo.iso"
        context.contentResolver.query(uri, arrayOf(OpenableColumns.DISPLAY_NAME), null, null, null)?.use {
            if (it.moveToFirst()) name = it.getString(0)
        }
        return runCatching {
            val descriptor = context.contentResolver.openFileDescriptor(uri, "r") ?: error("Não foi possível abrir.")
            descriptor.use {
                val info = readIso(it)
                if (info.truncated) error("A imagem está incompleta.")
                size = it.statSize
                fileName = name
                info
            }
        }
    }

    fun apply(uri: Uri, info: IsoInfo) {
        source = uri
        gameId = info.gameId ?: ""
        title = fileName.substringBeforeLast('.')
            .replace(Regex("^[A-Z]{4}_\\d{3}\\.\\d{2}\\.", RegexOption.IGNORE_CASE), "")
            .take(Opl.MAX_TITLE)
        cd = info.cd
    }
}

@Composable
private fun InstallScreen(drive: Pendrive?, form: InstallForm) {
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    var asking by remember { mutableStateOf(false) }
    val running = InstallJob.running

    val pickIso = rememberLauncherForActivityResult(ActivityResultContracts.OpenDocument()) { uri ->
        if (uri != null) {
            scope.launch {
                form.error = ""
                InstallJob.message = ""
                withContext(Dispatchers.IO) { form.load(context, uri) }.fold(
                    { form.apply(uri, it) },
                    { form.source = null; form.error = "Falha: ${it.message}" }
                )
            }
        }
    }
    val notifications = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { }

    val useUl = form.format == 2 || (form.format == 0 && form.size > Opl.FAT32_LIMIT)

    Column(Modifier.verticalScroll(rememberScrollState())) {
        if (drive == null) Text("Escolha o pendrive na aba Pendrive.", color = Muted)
        Button(onClick = { pickIso.launch(arrayOf("*/*")) }, enabled = !running, modifier = Modifier.fillMaxWidth()) {
            Text("Escolher ISO no celular")
        }
        if (form.error.isNotEmpty()) Text(form.error, color = Color(0xFFF87171))

        if (form.source != null) {
            Panel {
                Text(form.fileName, fontWeight = FontWeight.SemiBold)
                Text(Formatter.formatFileSize(context, form.size), color = Muted)
                OutlinedTextField(
                    value = form.title, onValueChange = { form.title = it.take(Opl.MAX_TITLE) },
                    label = { Text("Nome do jogo") }, singleLine = true, enabled = !running,
                    modifier = Modifier.fillMaxWidth()
                )
                OutlinedTextField(
                    value = form.gameId, onValueChange = { form.gameId = it.uppercase().take(11) },
                    label = { Text("ID (ex.: SLUS_200.02)") }, singleLine = true, enabled = !running,
                    modifier = Modifier.fillMaxWidth()
                )
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    FilterChip(selected = !form.cd, onClick = { form.cd = false }, label = { Text("DVD") }, enabled = !running)
                    FilterChip(selected = form.cd, onClick = { form.cd = true }, label = { Text("CD") }, enabled = !running)
                }
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    listOf("Automático", "ISO", "USBExtreme").forEachIndexed { index, label ->
                        FilterChip(selected = form.format == index, onClick = { form.format = index }, label = { Text(label) }, enabled = !running)
                    }
                }
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Checkbox(checked = form.verify, onCheckedChange = { form.verify = it }, enabled = !running)
                    Text("Verificar a cópia (recomendado)")
                }
            }
            Button(
                onClick = { asking = true },
                enabled = !running && drive != null && Opl.isValidId(form.gameId) && form.title.isNotBlank(),
                modifier = Modifier.fillMaxWidth()
            ) { Text("Instalar no pendrive") }
        }

        if (running) {
            LinearProgressIndicator(progress = { InstallJob.progress }, modifier = Modifier.fillMaxWidth().padding(top = 8.dp))
            OutlinedButton(onClick = { InstallJob.cancel() }, modifier = Modifier.fillMaxWidth()) { Text("Cancelar") }
        }
        Text(InstallJob.message, modifier = Modifier.padding(vertical = 8.dp), color = Muted)
    }

    val source = form.source
    if (asking && drive != null && source != null) {
        val format = if (useUl) "USBExtreme" else "ISO"
        Confirm("Instalar \"${Opl.sanitize(form.title)}\" no formato $format?", onYes = {
            asking = false
            if (Build.VERSION.SDK_INT >= 33) notifications.launch(Manifest.permission.POST_NOTIFICATIONS)
            InstallJob.start(context, Request(drive.tree, source, form.gameId, form.title, form.cd, useUl, form.verify))
        }, onNo = { asking = false })
    }
}
