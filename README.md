# AstroInventory

Gerenciador híbrido de inventário, missões e estruturas para **Astroneer** construído em **.NET 8 (C#)** com interface web local no tema **EXO Dynamics**, suportando **três modos** na mesma interface:

1. **Modo Tempo Real (In-Game):** leitura e alteração direta da mochila, cargas, Bytes, **missões**, **objetos montados (assemblies)** e spawn de itens/máquinas/veículos no jogo aberto via mod **UE4SS (Lua)**.
2. **Modo Offline (Save Editor):** leitura, edição e gravação em C# puro de arquivos `.savegame` no formato real **v53 (`0x35`)** (e fallback legado GVAS), com compressão **zlib 4 KiB (`windowBits = 12`, cabeçalho `48-89`)**, **backup automático obrigatório** e restauração com 1 clique.
3. **Modo Demo:** mochila e missões simuladas para explorar a interface, drag-and-drop, kits e montagens sem precisar abrir o jogo.

---

## Principais Recursos

- **Mochila Interativa (13 slots reais do Astroneer):**
  - 2 slots auxiliares nos ombros (`Aux Slot Left`, `Aux Slot Right`).
  - 8 slots centrais em grade 2×4 (`Item Slot 1`..`Item Slot 8`).
  - 3 slots de augments da Terrain Tool (`AugmentSlot1`..`AugmentSlot3`).
  - Drag-and-drop do catálogo direto para os slots, clique em slot vazio para selecionar alvo, e inspetor de slot para ajustar carga (`0–100%`), duplicar ou remover.
- **Catálogo com 136 itens em 2 abas:**
  - **Mochila & Recursos (72 — T1):** Recursos Naturais, Refinados, Atmosféricos, Compostos, Ferramentas, Augments, Módulos e Canisters.
  - **Impressos & Grandes (64 — T2–T4):** GTR (RTG), Bateria Média/Grande, Painéis Solares, Turbinas Eólicas (Média/Grande/XL), Máquinas (Fornalha, Centrífuga, Laboratório Químico, Condensador, Câmara de Pesquisa, Plataforma de Troca, Braço e Extrator Automático, Trituradores), Impressoras, Plataformas, Abrigos, Armazenamentos/Silos, Recipientes Médios/Grandes, Trator, Buggy, Rovers, Ônibus Espaciais e acessórios de veículo.
  - Busca instantânea em PT-BR e EN com redirecionamento rápido entre abas.
- **Gerenciador Completo de Missões (Tempo Real, Offline v53 & Demo):**
  - Importa automaticamente **todas** as missões de `AstroMissionsManager.AllMissions` (sem limite de 120) com títulos e descrições oficiais em PT-BR via UE4SS (`missions-catalog.json`), salvando um cache persistente em `%LOCALAPPDATA%\AstroInventory\missions-catalog-cache.json` para enriquecer também o **Modo Offline**.
  - Classifica e agrupa automaticamente as missões por linha (*Linha Principal*, *Exploração & Tecnologia (Série 2)*, *Automação & Energia (Série 3)*, *Veículos & Rovers*, *Galastropodes (Caracóis)*, *Ferrovia (Trens)*, *Mistério / Glitchwalkers*, *Megatech & Expansões* e *Eventos EXO*) com numeração sequencial (`#1`, `#2`, `#3`...) calculada pelo grafo de pré-requisitos.
  - Cards completos para **Ativas**, **Disponíveis** e **Concluídas**: descrição oficial, **item-chave**, seção **O que fazer / entregar** (tipo de ação, planeta, itens-alvo e barra de progresso), seção **Recompensas** (Bytes, itens físicos + quantidade, esquemas desbloqueados, cosméticos, tipo de entrega e indicador *Recuperável*) e botões clicáveis **← Anterior / Próxima →** para navegar pela cadeia.
  - Busca ampla por título, descrição, ID, item-alvo, planeta, recompensa, esquema ou linha, filtros de status com contagem, seletor por linha com barra de progresso, **Agrupar por Linha** e **Só desbloqueadas**.
  - Ações suportadas: **Marcar Concluída** (Ativas no Offline v53; Ativas/Disponíveis no Tempo Real e Demo), **Ativar** (Tempo Real/Demo), **Resgatar Recompensa** (`bPendingReward`) e **Concluir Todas**.
- **Objetos Montados / Assemblies (Tempo Real):**
  - Instancia estruturas completas em múltiplas camadas diretamente no mundo (ex.: plataforma com armazenamentos acoplados e recursos/hidrazinas preenchidos em todos os subslots) via ondas assíncronas com `EmplaceSlotItem`.
  - Inclui **6 montagens padrão** (`default-assemblies.json`) e um **construtor visual** para montar e salvar suas próprias estruturas personalizadas (`%LOCALAPPDATA%\AstroInventory\assemblies.json`).
- **Sincronização Real de Carga (`0–100%`):**
  - Lê e grava `UItemComponent:GetFullness()` / `SetAmountUsingFullness()` em recursos, gases e recipientes.
  - Lê e ajusta o frasco de hidrazina acoplado ao slot filho dos **Jetpacks de Hidrazina** e a carga de **Baterias** via `PowerComponent`.
  - Itens discretos (QT-RTG, Oxigenador, Augments, Pacotes) são exibidos sem porcentagens falsas.
- **Spawn Planetário Alinhado à Gravidade:**
  - Itens pequenos (T1) podem ser equipados direto em um slot livre/escolhido ou spawnados próximos ao jogador.
  - Itens impressos/grandes (T2–T4) são spawnados automaticamente no chão à frente do jogador com distância e altura proporcionais ao tier (`T2: 280/110`, `T3: 440/150`, `T4: 640/200`) e resolução de `PickupActor` via CDO.
- **Bytes de Pesquisa em Tempo Real & Offline:**
  - Lê o saldo real via `UResearchSystem::GetCurrentResearchPointBalance` (com fallback para `AstroGameState` e `PlayerState`) e no save v53 via `ResearchProgressionComponentContainer.CurrentPointBalance`.
  - Adiciona (`AddBytes`) ou define o total exato (`SetBytes`) via `UResearchSystem::AuthorityGrantResearchPoints` (com fallback para `CheatManager`), incluindo botões rápidos **`+1.000` / `+10.000` / `+50.000` / `+250.000`**.
- **Kits & Presets:**
  - 4 kits integrados (*Kit Exploração*, *Kit Base Inicial*, *Kit Mineração Profunda* e *Kit Mobilidade & Energia*).
  - Salve sua mochila atual como um novo kit personalizado (persistido em `%LOCALAPPDATA%\AstroInventory\presets.json`).
- **Segurança Total no Modo Offline (Saves v53 reais):**
  - Descoberta automática de saves **Steam** (`%LOCALAPPDATA%\Astro\Saved\SaveGames`) e detecção segura de contêineres **Xbox / MS Store (`wgs`)**.
  - Parser real **Astroneer v53 (`0x35`)** *byte-exact* (`StringTable` + `ObjectSaveRecord[]` + `RawPostObjectsTail`), lendo e editando mochila, Terrain Tool, Bytes, missões ativas/concluídas e `bPendingReward`.
  - Recompressão **100% compatível com o Astroneer** usando `BouncyCastle.Cryptography` com **janela zlib de 4 KiB (`windowBits = 12`, cabeçalho `0x48 0x89`)** e validação estrita (`DecompressStrictWindow12`) **antes** de sobrescrever qualquer arquivo em disco.
  - Backup automático obrigatório (`nome_save_YYYYMMDD_HHMMSS.bak` + `.meta.json` com SHA-256) antes de qualquer gravação e restauração com 1 clique (criando um backup pré-restauração de segurança antes de sobrescrever).

---

## Arquitetura

```mermaid
flowchart LR
    UI["Frontend Web (EXO Dynamics)\nHTML5 + CSS3 + ES Modules"] <-->|REST + SignalR / SSE| API["AstroInventory.WebApi\n(ASP.NET Core 8)"]
    API --> CORE["AstroInventory.Core\nModelos, Catálogos, Missões, Assemblies, Presets"]
    CORE -.-> RT["AstroInventory.RealtimeBridge\nIPC Atômico + FileSystemWatcher + Heartbeat"]
    CORE -.-> OFF["AstroInventory.SaveEditor\nDiscovery + Backup + ZLib wbits=12 + v53 / GVAS"]
    RT <-->|commands / state / heartbeat / missions-catalog.json| LUA["UE4SS Mod\nAstroInventoryBridge (Lua)"]
    LUA <-->|LoopInGameThreadWithDelay| GAME["Astroneer (UE 4.27.2)"]
    OFF <-->|Leitura / Backup / Gravação Atômica| SAV[("Arquivos .savegame")]
```

### Estrutura de Pastas

| Caminho | Descrição |
|---|---|
| `AstroInventory.sln` | Solução .NET 8 (fixada em `global.json`) |
| `src/AstroInventory.Core/` | Modelos de domínio (`BackpackState`, `MissionModels`, `AssemblyModels`), interfaces (`IInventoryProvider`, `IMissionProvider`, `IMissionCatalogService`, `IAssemblyRepository`), `MissionCatalogService`, `JsonAssemblyRepository`, `items-catalog.json` (136 itens), `missions-catalog.json` (baseline), `default-assemblies.json` (6 montagens), `default-presets.json` e `MockInventoryProvider` |
| `src/AstroInventory.RealtimeBridge/` | `AtomicJsonFileStore`, `IpcDirectoryWatcher` (monitora `state.json`, `heartbeat.json` e `missions-catalog.json`), `HeartbeatTracker` e `RealtimeInventoryProvider` |
| `src/AstroInventory.SaveEditor/` | Localizadores Steam/Xbox, `SaveBackupService`, `AstroSaveContainer` (16B + **zlib `windowBits = 12` via `BouncyCastle.Cryptography`**), `AstroSaveV53Codec`, `AstroSaveV53Mapper`, fallback `GvasCodec` e `OfflineSaveInventoryProvider` |
| `src/AstroInventory.WebApi/` | API REST (inventário, catálogo, presets, saves/backups, missões e assemblies), SignalR Hub (`/hubs/inventory`), SSE fallback (`/api/events`) e UI estática em `wwwroot/` (inclui `missions-panel.js` e `assemblies-panel.js`, sem necessidade de Node.js) |
| `ue4ss-mod/AstroInventoryBridge/` | Mod Lua zero-dependências para UE4SS (`main.lua`, `backpack_reader.lua`, `item_spawner.lua`, `missions_manager.lua`, `assembly_spawner.lua`, `ipc.lua`, `json.lua`, `config.lua`) |
| `scripts/deploy-ue4ss-mod.ps1` | Script PowerShell que instala o mod (compatível com UE4SS v3 `Win64\Mods` e v4 `Win64\ue4ss\Mods`) e registra no `mods.txt` |
| `tests/` | Suítes xUnit (`Core.Tests` 5/5, `RealtimeBridge.Tests` 4/4 e `SaveEditor.Tests` 7/7 — total **16 testes**) |

---

## Pré-requisitos

- **Windows 10/11**
- **[.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)** (`8.0.400+`)
- **Astroneer** (Steam recomendado para o Modo Tempo Real e edição direta de `.savegame`)
- **[UE4SS v4.0.0+](https://github.com/UE4SS-RE/RE-UE4SS/releases)** *(necessário apenas para o Modo Tempo Real)*

> Não é necessário instalar Node.js nem npm: o frontend é servido diretamente pelo ASP.NET Core (incluindo `signalr.min.js` local em `wwwroot/lib/signalr/`).

---

## Instalação e Uso

### 1. Clonar o repositório e executar os testes

```powershell
git clone https://github.com/hamadakio/astromoods.git
cd astromoods
dotnet build AstroInventory.sln
dotnet test AstroInventory.sln
```

### 2. Iniciar a Interface Web

```powershell
dotnet run --project src/AstroInventory.WebApi
```

Abra no navegador (ou em uma segunda tela): **http://localhost:5080**

### 3. Configurar o Modo Tempo Real (UE4SS — Steam)

1. Feche o Astroneer.
2. Baixe o `UE4SS_v4.0.0.zip` em https://github.com/UE4SS-RE/RE-UE4SS/releases e extraia o conteúdo dentro da pasta `Win64` do jogo (onde fica `Astro-Win64-Shipping.exe`), por exemplo:
   ```text
   C:\Program Files (x86)\Steam\steamapps\common\ASTRONEER\Astro\Binaries\Win64
   ```
   *(ou `E:\SteamLibrary\steamapps\common\ASTRONEER\Astro\Binaries\Win64`, se estiver em outra biblioteca Steam).*
3. Instale e habilite o mod **`AstroInventoryBridge`** executando:
   ```powershell
   .\scripts\deploy-ue4ss-mod.ps1 -GameWin64Path "C:\Caminho\Para\ASTRONEER\Astro\Binaries\Win64"
   ```
   O script detecta automaticamente `ue4ss\Mods` (UE4SS v4) ou `Mods` (UE4SS v3), garante o `enabled.txt`, registra `AstroInventoryBridge : 1` no `mods.txt` e cria a pasta IPC em `%LOCALAPPDATA%\AstroInventory\ipc`.
4. Abra o **Astroneer pela Steam**, entre em um save e aguarde ~2 segundos.
5. Em http://localhost:5080, selecione **Tempo Real** no topo.

#### Indicadores de status no HUD (Modo Tempo Real)
- 🟢 **UE4SS • Pronto (Em Jogo):** conectado e mochila estabilizada — pronto para equipar, spawnar, remover, ajustar cargas, gerenciar missões e instanciar montagens.
- 🟡 **UE4SS • Carregando / Menu:** conectado ao jogo, mas ainda no menu ou tela de carregamento.
- 🟡 **UE4SS Instável:** atraso no recebimento do `heartbeat.json`.
- 🟠 **UE4SS Offline:** jogo fechado, UE4SS ausente ou mod não carregado.

### 4. Usar Missões (Tempo Real & Offline)

1. Abra a aba **Missões** na coluna direita.
2. Ao entrar em um save no **Modo Tempo Real** uma vez, o mod UE4SS exporta todas as missões oficiais (títulos, descrições, objetivos, itens-alvo, recompensas, esquemas e dependências) para `missions-catalog.json`.
3. O backend salva esse catálogo em `%LOCALAPPDATA%\AstroInventory\missions-catalog-cache.json` — assim, ao carregar um `.savegame` no **Modo Offline**, as missões ativas, disponíveis e concluídas também aparecem com todas as descrições e linhas organizadas.
4. Caso atualize o mod Lua com o jogo aberto, pressione **`Ctrl+R`** dentro do Astroneer (hot-reload do UE4SS) ou reabra o jogo uma vez para gerar o catálogo atualizado.

### 5. Usar Objetos Montados / Assemblies (Tempo Real)

1. Abra a aba **Montagens** na coluna direita (no Modo Tempo Real dentro de um save).
2. Clique em **Spawnar** em uma das 6 estruturas prontas (ex.: plataforma com armazenamentos e hidrazinas acopladas) ou crie a sua própria escolhendo item raiz, módulos acoplados e preenchimento automático de subslots.

### 6. Usar o Modo Offline (`.savegame`)

1. Selecione **Offline (.savegame)** no topo ou clique em **Gerenciar Saves**.
2. Escolha um save detectado da pasta Steam (`%LOCALAPPDATA%\Astro\Saved\SaveGames`) ou informe manualmente o caminho de qualquer arquivo `.savegame`.
   - *Saves da Microsoft Store / Xbox (`wgs`) são detectados e exibidos como somente-leitura por segurança contra conflitos de Cloud Sync.*
3. Edite mochila (remoção / carga), **Bytes** ou **Missões** (concluir missões ativas e limpar `bPendingReward`). *(Para adicionar itens inéditos ou instanciar montagens em um save v53 real, use o Modo Tempo Real e salve o jogo.)*
4. Clique em **Salvar Save** (ou **Gravar Alterações**) — um backup automático `nome_save_YYYYMMDD_HHMMSS.bak` será criado em `AstroInventoryBackups\` antes da gravação validada com `windowBits = 12` (`48-89`).
5. Para reverter qualquer edição, abra **Gerenciar Saves** e clique em **Restaurar** no backup desejado.

---

## Protocolo IPC (Modo Tempo Real)

Todos os arquivos de troca ficam em `%LOCALAPPDATA%\AstroInventory\ipc\` (configurável em `src/AstroInventory.WebApi/appsettings.json` e `ue4ss-mod/AstroInventoryBridge/Scripts/config.lua`):

| Arquivo | Direção | Função |
|---|---|---|
| `commands.json` | `.NET` → `Lua` | Envia comandos (`SpawnItem`, `RemoveSlotItem`, `ClearBackpack`, `SetItemAmount`, `ApplyKit`, `UtilityAction`, `RefreshState`, `CompleteMission`, `ActivateMission`, `ClaimMissionReward`, `CompleteAllMissions`, `SpawnAssembly`) com `sequence` monotônico e `commandId` |
| `state.json` | `Lua` → `.NET` | Estado atual dos 13 slots, vitais (O₂, Energia, Bytes), lista de missões ativas/concluídas, `inGameplay`, `saveName` e `lastAck` |
| `missions-catalog.json` | `Lua` → `.NET` | Dump completo de `AstroMissionsManager.AllMissions` (exportado uma vez por sessão e ao clicar em **Atualizar**) com títulos, descrições, objetivos, itens-alvo, recompensas, esquemas, cosméticos e links de cadeia |
| `heartbeat.json` | `Lua` → `.NET` | Sinal periódico (1 s) indicando mod ativo, versão e modo da API UE4SS |

- A escrita é atômica (`.tmp` → rename) em ambos os lados.
- O `.NET` inicializa o contador `sequence` com timestamp Unix em ms e só aceita `lastAck` com igualdade exata, evitando que ACKs antigos respondam comandos após reinícios.
- O mod Lua ignora comandos antigos já presentes em `commands.json` ao abrir o jogo e sempre executa chamadas Unreal dentro da Game Thread (`LoopInGameThreadWithDelay`, com fallback para `LoopAsync` + `ExecuteInGameThread`).

---

## Formato `.savegame` (Modo Offline)

- **Bytes `0..11`:** Magic header fixo (`BE 40 37 4A EE 0B 74 A3 01 00 00 00`).
- **Bytes `12..15`:** `uint32` *little-endian* com o tamanho do payload descompactado.
- **Bytes `16..EOF`:** Fluxo **Zlib** com **janela deslizante estrita de 4 KiB (`windowBits = 12`, cabeçalho `0x48 0x89`)**.
  - *Nota técnica:* o `System.IO.Compression.ZLibStream` padrão do .NET comprime com `windowBits = 15` (`0x78 0x9C`), que o Astroneer rejeita ao carregar o save. Por isso a gravação usa `Org.BouncyCastle.Utilities.Zlib.ZStream` (`BouncyCastle.Cryptography`) com `deflateInit(Z_DEFAULT_COMPRESSION, 12)`.
  - Antes de substituir o arquivo real, `WriteAtomicValidated` valida o cabeçalho `0x48`, o tamanho descompactado e executa `DecompressStrictWindow12` comparando byte-a-byte com o payload em memória.
- **Payload interno Astroneer v53 (`0x35`):**
  - Cabeçalho `GVAS` → `AstroSave` → `StringTable` → `ObjectSaveRecord[]` → `RawPostObjectsTail` preservado *byte-exact*.
  - Trata corretamente índices não-zero de `"None"` na `StringTable`.
  - Fallback automático para GVAS legado quando aplicável.

---

## Solução de Problemas

- **Aparece `UE4SS Offline` mesmo com o jogo aberto:** confirme que `dwmapi.dll` e `ue4ss\UE4SS.dll` estão em `Astro\Binaries\Win64` e que `AstroInventoryBridge : 1` consta em `ue4ss\Mods\mods.txt`. Verifique também `ue4ss\UE4SS.log`.
- **Atualizei os scripts Lua, mas nada mudou no jogo:** pressione **`Ctrl+R`** dentro do Astroneer (hot-reload do UE4SS) ou feche e reabra o jogo pela Steam.
- **Missões aparecem sem descrição ou sem recompensas detalhadas:** entre em um save com o **Modo Tempo Real** ativo uma vez (e pressione **Atualizar** ou `Ctrl+R` no jogo) para gerar `%LOCALAPPDATA%\AstroInventory\ipc\missions-catalog.json` e o cache offline.
- **Um save editado anteriormente no Offline não carrega:** restaure o backup `.bak` correspondente em `%LOCALAPPDATA%\Astro\Saved\SaveGames\AstroInventoryBackups\` (ou pelo modal **Gerenciar Saves**). A partir desta versão com `windowBits = 12` (`48-89`), todas as gravações offline são estritamente validadas para o formato do Astroneer.
- **A interface web não atualizou após atualização:** pressione **`Ctrl+F5`** em http://localhost:5080 para recarregar JS/CSS sem cache.
- **Algum item específico falhou ao spawnar:** procure por `[AstroInventoryBridge]` em `Astro\Binaries\Win64\ue4ss\UE4SS.log` para ver o caminho `itemTypePath` ou `PickupActor` exato da sua build do jogo e ajuste em `src/AstroInventory.Core/Data/items-catalog.json`.
- **Bytes de Pesquisa não atualizam no jogo:** confirme que o Astroneer foi reiniciado/recarregado após atualizar o mod Lua para carregar a chamada nativa de `Default__ResearchSystem:AuthorityGrantResearchPoints`. Se falhar, verifique `grant_research_bytes failed` no `UE4SS.log`.

---

## Referências

- [AstroTechies/ModdingKit](https://github.com/AstroTechies/ModdingKit) — classes, blueprints e caminhos `ItemType` do Astroneer
- [DanTDMJrYT/Astroneer-AstroCore](https://github.com/DanTDMJrYT/Astroneer-AstroCore) — pesquisa sobre slots, `USlotsComponent` e spawn planetário
- [UE4SS-RE/RE-UE4SS](https://github.com/UE4SS-RE/RE-UE4SS) e [docs.ue4ss.com](https://docs.ue4ss.com) — runtime e API Lua para Unreal Engine 4.27
- [BouncyCastle.Cryptography](https://www.bouncycastle.org/csharp/) — codec zlib gerenciado em C# com suporte a `windowBits = 12`
