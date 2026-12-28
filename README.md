# AstroInventory

Gerenciador híbrido de inventário para **Astroneer** construído em **.NET 8 (C#)** com interface web local no tema **EXO Dynamics**, suportando **três modos** na mesma interface:

1. **Modo Tempo Real (In-Game):** leitura e alteração direta da mochila, cargas e spawn de itens/máquinas/veículos no jogo aberto via mod **UE4SS (Lua)**.
2. **Modo Offline (Save Editor):** leitura, edição e gravação em C# puro de arquivos `.savegame` com **backup automático obrigatório** e restauração com 1 clique.
3. **Modo Demo:** mochila simulada para explorar a interface, drag-and-drop e kits sem precisar abrir o jogo.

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
- **Sincronização Real de Carga (`0–100%`):**
  - Lê e grava `UItemComponent:GetFullness()` / `SetAmountUsingFullness()` em recursos, gases e recipientes.
  - Lê e ajusta o frasco de hidrazina acoplado ao slot filho dos **Jetpacks de Hidrazina** e a carga de **Baterias** via `PowerComponent`.
  - Itens discretos (QT-RTG, Oxigenador, Augments, Pacotes) são exibidos sem porcentagens falsas.
- **Spawn Planetário Alinhado à Gravidade:**
  - Itens pequenos (T1) podem ser equipados direto em um slot livre/escolhido ou spawnados próximos ao jogador.
  - Itens impressos/grandes (T2–T4) são spawnados automaticamente no chão à frente do jogador com distância e altura proporcionais ao tier (`T2: 280/110`, `T3: 440/150`, `T4: 640/200`) e resolução de `PickupActor` via CDO.
- **Bytes de Pesquisa em Tempo Real & Offline:**
  - Lê o saldo real via `UResearchSystem::GetCurrentResearchPointBalance` (com fallback para `AstroGameState` e `PlayerState`).
  - Adiciona (`AddBytes`) ou define o total exato (`SetBytes`) via `UResearchSystem::AuthorityGrantResearchPoints` (com fallback para `CheatManager`), incluindo botões rápidos **`+1.000` / `+10.000` / `+50.000` / `+250.000`** e exibição do saldo atual no modal.
- **Kits & Presets:**
  - 4 kits integrados (*Kit Exploração*, *Kit Base Inicial*, *Kit Mineração Profunda* e *Kit Mobilidade & Energia*).
  - Salve sua mochila atual como um novo kit personalizado (persistido em `%LOCALAPPDATA%\AstroInventory\presets.json`).
- **Segurança Total no Modo Offline:**
  - Descoberta automática de saves **Steam** (`%LOCALAPPDATA%\Astro\Saved\SaveGames`) e detecção segura de contêineres **Xbox / MS Store (`wgs`)**.
  - Backup automático obrigatório (`nome_save_YYYYMMDD_HHMMSS.bak` + `.meta.json` com SHA-256) antes de qualquer gravação.
  - Restauração com 1 clique (criando um backup pré-restauração de segurança antes de sobrescrever).
  - Parser GVAS *byte-exact* que preserva integralmente seções não editadas.

---

## Arquitetura

```mermaid
flowchart LR
    UI["Frontend Web (EXO Dynamics)\nHTML5 + CSS3 + ES Modules"] <-->|REST + SignalR / SSE| API["AstroInventory.WebApi\n(ASP.NET Core 8)"]
    API --> CORE["AstroInventory.Core\nModelos, Catálogo, Presets, IInventoryProvider"]
    CORE -.-> RT["AstroInventory.RealtimeBridge\nIPC Atômico + FileSystemWatcher + Heartbeat"]
    CORE -.-> OFF["AstroInventory.SaveEditor\nDiscovery + Backup + Container ZLib + GVAS"]
    RT <-->|commands.json / state.json / heartbeat.json| LUA["UE4SS Mod\nAstroInventoryBridge (Lua)"]
    LUA <-->|LoopInGameThreadWithDelay| GAME["Astroneer (UE 4.27.2)"]
    OFF <-->|Leitura / Backup / Gravação Atômica| SAV[("Arquivos .savegame")]
```

### Estrutura de Pastas

| Caminho | Descrição |
|---|---|
| `AstroInventory.sln` | Solução .NET 8 (fixada em `global.json`) |
| `src/AstroInventory.Core/` | Modelos de domínio, `IInventoryProvider`, `items-catalog.json` (136 itens), `default-presets.json` e `MockInventoryProvider` |
| `src/AstroInventory.RealtimeBridge/` | `AtomicJsonFileStore`, `IpcDirectoryWatcher`, `HeartbeatTracker` e `RealtimeInventoryProvider` |
| `src/AstroInventory.SaveEditor/` | Localizadores Steam/Xbox, `SaveBackupService`, `AstroSaveContainer` (16B + `ZLibStream`), `GvasCodec` e `OfflineSaveInventoryProvider` |
| `src/AstroInventory.WebApi/` | API REST, SignalR Hub (`/hubs/inventory`), SSE fallback (`/api/events`) e UI estática em `wwwroot/` (sem necessidade de Node.js) |
| `ue4ss-mod/AstroInventoryBridge/` | Mod Lua zero-dependências para UE4SS (`main.lua`, `backpack_reader.lua`, `item_spawner.lua`, `ipc.lua`, `json.lua`, `config.lua`) |
| `scripts/deploy-ue4ss-mod.ps1` | Script PowerShell que instala o mod (compatível com UE4SS v3 `Win64\Mods` e v4 `Win64\ue4ss\Mods`) e registra no `mods.txt` |
| `tests/` | Suítes xUnit (`Core.Tests`, `RealtimeBridge.Tests` e `SaveEditor.Tests`) |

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
- 🟢 **UE4SS • Pronto (Em Jogo):** conectado e mochila estabilizada — pronto para equipar, spawnar, remover e ajustar cargas.
- 🟡 **UE4SS • Carregando / Menu:** conectado ao jogo, mas ainda no menu ou tela de carregamento.
- 🟡 **UE4SS Instável:** atraso no recebimento do `heartbeat.json`.
- 🟠 **UE4SS Offline:** jogo fechado, UE4SS ausente ou mod não carregado.

### 4. Usar o Modo Offline (`.savegame`)

1. Selecione **Offline (.savegame)** no topo ou clique em **Gerenciar Saves**.
2. Escolha um save detectado da pasta Steam (`%LOCALAPPDATA%\Astro\Saved\SaveGames`) ou informe manualmente o caminho de qualquer arquivo `.savegame`.
   - *Saves da Microsoft Store / Xbox (`wgs`) são detectados e exibidos como somente-leitura por segurança contra conflitos de Cloud Sync.*
3. Edite os slots da mochila, aplique kits ou clique no badge de **Bytes** para ajustar o saldo de pesquisa.
4. Clique em **Salvar Save** (ou **Gravar Alterações**) — um backup automático `nome_save_YYYYMMDD_HHMMSS.bak` será criado em `AstroInventoryBackups\` antes da gravação validada.
5. Para reverter qualquer edição, abra **Gerenciar Saves** e clique em **Restaurar** no backup desejado.

---

## Protocolo IPC (Modo Tempo Real)

Todos os arquivos de troca ficam em `%LOCALAPPDATA%\AstroInventory\ipc\` (configurável em `src/AstroInventory.WebApi/appsettings.json` e `ue4ss-mod/AstroInventoryBridge/Scripts/config.lua`):

| Arquivo | Direção | Função |
|---|---|---|
| `commands.json` | `.NET` → `Lua` | Envia comandos (`SpawnItem`, `RemoveSlotItem`, `ClearBackpack`, `SetItemAmount`, `ApplyKit`, `UtilityAction`, `RefreshState`) com `sequence` monotônico e `commandId` |
| `state.json` | `Lua` → `.NET` | Estado atual dos 13 slots, vitais (O₂, Energia, Bytes), `inGameplay`, `saveName` e `lastAck` |
| `heartbeat.json` | `Lua` → `.NET` | Sinal periódico (1 s) indicando mod ativo, versão e modo da API UE4SS |

- A escrita é atômica (`.tmp` → rename) em ambos os lados.
- O `.NET` inicializa o contador `sequence` com timestamp Unix em ms e só aceita `lastAck` com igualdade exata, evitando que ACKs antigos respondam comandos após reinícios.
- O mod Lua ignora comandos antigos já presentes em `commands.json` ao abrir o jogo e sempre executa chamadas Unreal dentro da Game Thread (`LoopInGameThreadWithDelay`, com fallback para `LoopAsync` + `ExecuteInGameThread`).

---

## Formato `.savegame` (Modo Offline)

- **Bytes `0..11`:** Magic header fixo (`BE 40 37 4A EE 0B 74 A3 01 00 00 00`).
- **Bytes `12..15`:** `uint32` *little-endian* com o tamanho do payload descompactado.
- **Bytes `16..EOF`:** Fluxo **Zlib** (`System.IO.Compression.ZLibStream`) contendo o payload **GVAS**.
- Todas as propriedades e blocos binários não modificados são copiados *byte-exact* do buffer original.
- Após gravar o arquivo temporário, o app relê e valida a descompactação completa antes de substituir o `.savegame` real.

---

## Solução de Problemas

- **Aparece `UE4SS Offline` mesmo com o jogo aberto:** confirme que `dwmapi.dll` e `ue4ss\UE4SS.dll` estão em `Astro\Binaries\Win64` e que `AstroInventoryBridge : 1` consta em `ue4ss\Mods\mods.txt`. Verifique também `ue4ss\UE4SS.log`.
- **Atualizei os scripts Lua, mas nada mudou no jogo:** feche e reabra o Astroneer pela Steam (o UE4SS carrega os scripts Lua na inicialização).
- **A interface web não atualizou após atualização:** pressione **`Ctrl+F5`** em http://localhost:5080 para recarregar JS/CSS sem cache.
- **Algum item específico falhou ao spawnar:** procure por `[AstroInventoryBridge]` em `Astro\Binaries\Win64\ue4ss\UE4SS.log` para ver o caminho `itemTypePath` ou `PickupActor` exato da sua build do jogo e ajuste em `src/AstroInventory.Core/Data/items-catalog.json`.
- **Bytes de Pesquisa não atualizam no jogo:** confirme que o Astroneer foi reiniciado após atualizar o mod Lua para carregar a chamada nativa de `Default__ResearchSystem:AuthorityGrantResearchPoints`. Se falhar, verifique `grant_research_bytes failed` no `UE4SS.log`.

---

## Referências

- [AstroTechies/ModdingKit](https://github.com/AstroTechies/ModdingKit) — classes, blueprints e caminhos `ItemType` do Astroneer
- [DanTDMJrYT/Astroneer-AstroCore](https://github.com/DanTDMJrYT/Astroneer-AstroCore) — pesquisa sobre slots, `USlotsComponent` e spawn planetário
- [UE4SS-RE/RE-UE4SS](https://github.com/UE4SS-RE/RE-UE4SS) e [docs.ue4ss.com](https://docs.ue4ss.com) — runtime e API Lua para Unreal Engine 4.27
