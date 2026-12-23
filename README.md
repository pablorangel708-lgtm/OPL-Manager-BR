# OPL Manager BR

Gerenciador de jogos de PlayStation 2 para uso com o Open PS2 Loader (OPL). Windows 10/11, C#, .NET 10 e WPF.

Use apenas com cópias de jogos que você possui.

## Versão Android (pasta `android/`)

Para usar com um pendrive FAT32 ligado ao celular por cabo OTG (Android 8 ou superior):

- Escolher o pendrive, criar as pastas do OPL e ver o espaço livre.
- Instalar ISO do celular em DVD/CD ou USBExtreme, com verificação e cancelamento.
- Listar os jogos do pendrive e gravar capas.

Ainda não tem: biblioteca com categorias, restauração de UL para ISO e remoção de jogos.

O APK é gerado em **Actions → Compilar Android** (artefato `OPLManagerBR-Android`).
Cada compilação usa uma assinatura temporária: para atualizar, desinstale a versão anterior antes.

## Recursos (versão Windows)

- Início: total de jogos, espaço, DVD/CD, jogos sem capa e últimas atividades.
- Biblioteca: importar ISOs, ler o ID no próprio disco, pesquisar, categorias, ordenar, editar, SHA-256.
- Instalar: ISO nas pastas DVD/CD ou USBExtreme (UL) com `ul.cfg`, com progresso, cancelamento e verificação.
- Dispositivos: sistema de arquivos, espaço, criação das pastas do OPL, lista de jogos e restauração de UL para ISO.
- Capas: importação manual ou em lote e envio para `ART/` (140x200).
- Configurações: pastas de jogos, cor de destaque e verificação padrão.

## Limitações desta versão

- O programa **não formata** dispositivos. Use FAT32 com tabela MBR e uma única partição.
- Aceita apenas `.iso` (2048 bytes por setor). Não converte BIN/CUE.
- Não desfragmenta. O OPL pode exigir arquivos contíguos: copie para um dispositivo recém-formatado.
- Não baixa capas da internet.
- Idioma: somente português do Brasil. Tema: escuro.
- A verificação relê a cópia, mas o Windows pode atender parte da leitura pelo cache. Ejete o dispositivo com segurança.

## Estrutura

| Caminho | Conteúdo |
|---|---|
| `src/OplManager.Core` | Regras: ISO, `ul.cfg`, instalação, dispositivos e dados (sem interface) |
| `src/OplManager.App` | Interface WPF (`Views/` = uma tela por arquivo, `Theme.xaml` = visual) |
| `tests/OplManager.Tests` | Testes automáticos da lógica |
| `.github/workflows/build.yml` | Testa, compila, abre o programa e publica |

## Enviar pelo celular (Android)

Use o navegador (Chrome) em github.com. Se algum botão não aparecer, ative "Site para computador" no menu do Chrome.

1. Abra o repositório **OPL-Manager-BR**.
2. **Add file → Create new file**. No nome, digite exatamente `.github/workflows/build.yml` (as barras criam as pastas). Cole o conteúdo do arquivo `build.yml` e toque em **Commit changes**.
3. **Add file → Upload files**. Escolha `OPL-Manager-BR-fonte.zip` (não extraia) e toque em **Commit changes**.
4. Abra **Actions**. A execução extrai o ZIP, grava os arquivos no repositório, testa e compila.
5. Com o ícone verde, abra a execução e baixe o executável em **Artifacts** (vem dentro de um ZIP).

Se o passo de extração falhar ao enviar o commit: **Settings → Actions → General → Workflow permissions → Read and write permissions**, e execute de novo.

Se a execução falhar, abra o passo com o X vermelho e copie as mensagens de erro para corrigir o código.

## Publicar uma versão (Releases)

**Actions → Compilar OPL Manager BR → Run workflow**, informe a versão (ex.: `1.0.0`). O `.exe` e o SHA-256 aparecem em **Releases**.

## Alterar um arquivo depois

Abra o arquivo no GitHub, toque no lápis, substitua o conteúdo e faça o commit. A compilação roda sozinha.

## Aviso do Windows

O executável não tem assinatura digital; o SmartScreen pode mostrar um alerta na primeira abertura.
