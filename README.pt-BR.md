# King's Valley II — The Seal of El Giza

🇺🇸 [Read in English](README.md) (o README completo, com todos os detalhes técnicos)

Uma reconstrução em C# do jogo de plataforma e quebra-cabeça da Konami de 1988 para MSX, **King's Valley II: The
Seal of El Giza** (também escrito *King's Valley 2*), com as versões **MSX1**, **MSX2** e o cartucho **Edit
Contest**. Feito com .NET 10, MonoGame, Nez e Gum.

[![CI](https://github.com/wagenheimer/kings-valley-2/actions/workflows/ci.yml/badge.svg)](https://github.com/wagenheimer/kings-valley-2/actions/workflows/ci.yml)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)](https://dotnet.microsoft.com/download/dotnet/10.0)

Explore salas de pirâmide ligadas entre si, pegue todas as joias (soulstones) e chegue à saída. Ferramentas,
armas de arremesso, múmias, portas giratórias e chão que desmorona transformam cada fase num quebra-cabeça. O
projeto reconstrói o comportamento a partir das rotinas do cartucho e extrai gráficos, fases e áudio de uma ROM
compatível que **você** fornece.

**Por que eu fiz:** este é o jogo que eu mais joguei quando criança, e foi no editor dele que construí minhas
primeiras pirâmides. A história está no post
[King's Valley 2: o jogo que me ensinou a criar fases](https://wagenheimer.com/pt/blog/kings-valley-ii-remake-dream-level-editor),
e todos os meus projetos MSX ficam em [msx.wagenheimer.com](https://msx.wagenheimer.com/pt/).

<p align="center">
  <img src="docs/en/media/msx_comparison.png" width="100%" alt="A campanha original com gráficos de MSX2 e de MSX1">
</p>

**Nenhuma ROM de cartucho está incluída.** A extração roda dentro do aplicativo, em C#; não precisa de openMSX
nem de BIOS de MSX. O patch da FRS que vem junto tem uma licença própria, não comercial.

[Site](https://msx.wagenheimer.com/kings-valley-2/pt/) · [Baixar](https://github.com/wagenheimer/kings-valley-2/releases/latest) · [Como começar](#como-começar) · [Compilar](#compilar-a-partir-do-código) · [Perguntas frequentes](#perguntas-frequentes)

## O que dá para jogar

| Edição | Conteúdo | Apresentação e progresso |
| --- | --- | --- |
| Original — MSX2 | 60 fases originais | Gráficos, paletas e animações nativos da SCREEN 5; o fluxo original da campanha. |
| Original — MSX1 | 60 fases originais | Gráficos nativos da SCREEN 2, 256×192 centralizados no quadro de 256×212, sem esticar. |
| Edit Contest — MSX2 | 20 desafios independentes | Publicação → autor → tema visual → desafio. Conclusões, recordes e saves próprios. |

<p align="center">
  <img src="docs/en/media/showcase_action.gif" width="512" alt="Vick atravessando a primeira fase, com escadas, ferramentas e joias">
  <img src="docs/en/media/showcase_editor.gif" width="512" alt="O editor de fases com paletas, Inspector e a visão da fase inteira">
</p>

Além das fases, há um **editor de fases** completo (exporta documentos `.kv2level` para compartilhar, sem nada da
ROM dentro, verifica a fase antes do teste levando você direto a cada problema, mostra um minimapa da fase e um navegador das fases do cartucho com miniaturas desenhadas com a arte do próprio cartucho), três **slots de save** com miniatura, o **Sound Test** com a música do cartucho e o **quebra-cabeça
5 × 5** do final. Teclado e gamepad são totalmente suportados; mouse e toque funcionam como um esquema de controle
ainda em evolução: toque onde o Vick deve ir e ele encontra o caminho.

## Como começar

Baixe um pacote em [Releases](https://github.com/wagenheimer/kings-valley-2/releases) (Windows x64, Linux x64,
macOS Intel e macOS Apple Silicon) ou [compile a partir do código](#compilar-a-partir-do-código).

1. Abra o **Cartridge Setup**: aparece no primeiro uso e depois pelo **F12** ou **ROM SETUP** no menu do sistema.
2. Escolha **BROWSE** e selecione sua `.rom`, `.bin` ou `.zip` compatível, ou coloque a ROM ao lado do executável
   (ou na pasta `roms/`) e escolha **SCAN**.
3. Selecione o cartucho e escolha **EXTRACT SELECTED**.
4. Espere o resultado. Cada edição tem prontidão de áudio e de gráficos separada.
5. Escolha **PLAY**. Para a edição especial, use **GAME → CONTEST**.

**Você não precisa de todas as ROMs.** Uma ROM original de MSX2 ou de MSX1 basta para a campanha; o Contest é um
cartucho à parte. A lista exata de revisões aceitas, com o SHA-1 de cada uma, está na seção
[Exact supported cartridges](README.md#exact-supported-cartridges) do README em inglês.

Cada extração gera um **relatório HTML offline** (em inglês) com prévias de telas, sprites e sons, inventário de
arquivos e limitações. Tudo vai para a pasta **Música/MSXMusic** do seu usuário, compartilhada com o
[MSXScope](https://github.com/wagenheimer/MsxAudio).

## Compilar a partir do código

Instale o [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) e o Git:

```bash
git clone --recursive https://github.com/wagenheimer/kings-valley-2.git
cd kings-valley-2
dotnet tool restore
dotnet build KingsValley.slnx
dotnet run --project src/KingsValley.Desktop
```

Num checkout que já existe, rode `git submodule update --init --recursive`. Os testes:

```bash
dotnet test KingsValley.slnx
```

Quer ajudar? Leia o [CONTRIBUTING.md](CONTRIBUTING.md) (tem uma parte em português).

## Perguntas frequentes

**É um lançamento oficial da Konami?** Não. É um projeto independente de reconstrução e preservação.
*King's Valley II: The Seal of El Giza* e seu conteúdo original pertencem à Konami.

**Preciso ter o cartucho?** Sim. O repositório não traz ROM, gráficos extraídos nem áudio gravado. Você fornece
uma imagem de cartucho compatível, e a extração roda localmente na sua máquina.

**"King's Valley 2" e "King's Valley II" são o mesmo jogo?** Sim. As duas grafias se referem à continuação de
1988 da Konami para MSX, *The Seal of El Giza*.

**Preciso do openMSX ou de uma BIOS de MSX?** Não. A extração é feita em C# dentro do aplicativo.

**Posso criar e compartilhar minhas fases?** Sim. O editor exporta documentos `.kv2level` portáteis, que contêm só
os dados da fase; quem recebe precisa da extração do cartucho correspondente para jogar.

**O código é aberto?** O código, a documentação e as ferramentas originais têm licença MIT. O conteúdo da Konami
não está incluído, e os patches da FRS mantêm seus próprios termos não comerciais. Veja [LICENSE](LICENSE) e
[NOTICE.md](NOTICE.md).

## Projetos relacionados

- [Reconstrução do King's Valley I](https://github.com/wagenheimer/kings-valley-1): o original de 1985, refeito a partir do cartucho.
- [MSXScope](https://github.com/wagenheimer/MsxAudio): o player e extrator de música de MSX usado por este jogo.
- [MsxGraphics](https://github.com/wagenheimer/MsxGraphics): os decodificadores de vídeo do MSX e o relatório de extração, compartilhados pelos dois King's Valley.
- [Todos os projetos MSX](https://msx.wagenheimer.com/pt/): o hub com os sites dos projetos.

## Trailer

Assista ao [trailer do editor de fases no YouTube](https://www.youtube.com/watch?v=vPjP-x6xi68) (16:9, 1080p60,
1 min 20 s) ou à [versão vertical como YouTube Short](https://www.youtube.com/shorts/Rj_F1fZUz2s) (1080x1920, 30 s).
Todas as imagens foram capturadas da versão 1.2.0 rodando com conteúdo extraído na máquina do autor; nada
foi redesenhado.

| Cena | O que mostra |
| --- | --- |
| **O editor de fases** | King's Valley II versão 1.2.0: crie suas pirâmides com a arte real do cartucho. |
| **Comece de qualquer fase** | From Game: as 140 fases dos cartuchos de MSX1, MSX2 e do Edit Contest. As originais ficam intactas. |
| **Arte real, três visualizações** | O navegador de fases nas visões Grade, Cartões e Grande, todas com a arte do próprio cartucho. |
| **Todas as salas de uma vez** | A fase inteira: pinte entre salas, dê zoom e percorra o mapa todo. |
| **Seis pirâmides, dois cartuchos** | Trocando o tema da pirâmide e entre os gráficos de MSX1 e MSX2; as edições continuam. |
| **Pinte suas salas** | Paredes sólidas, blocos macios e escadas. |
| **Mude de ideia à vontade** | Preencha áreas inteiras de uma vez; cada traço é um Desfazer. |
| **Vick, a porta, as soul stones** | Colocando o início do jogador, a porta de saída e cada soul stone que a abre. |
| **Múmias e guardas** | Inimigos desenhados como o jogo os mostra primeiro. |
| **Picaretas, bumerangues, armadilhas** | Todos os itens e mecanismos do original. |
| **Arraste tudo para o lugar** | Objetos andam por células inteiras, e o Desfazer os devolve. |
| **Ache problemas antes de jogar** | A verificação (F7) encontra e corrige uma soul stone enterrada na parede. |
| **Aumente sua pirâmide** | Até 64 salas, com um mapa da fase ao vivo. |
| **Jogue na hora** | F5 testa com as regras e inimigos reais; Escape volta ao editor. |
| **Crie. Teste. Compartilhe.** | Livre e de código aberto. Você fornece uma ROM suportada; King's Valley II é (c) Konami. |
