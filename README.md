# CodeDocs.CSharp

C# の `.sln` / `.slnx` / `.csproj` を Roslyn・MSBuild で静的解析し、API ドキュメントを生成する CLI ツールです。HTML、複数ファイルの Markdown、単一ファイルの Markdown、JSON に対応します。

> Document what the compiler can know, not what the tool can guess.

コンパイラが把握できる型・メンバ・シグネチャ・構造的関係・XML Documentation を記録します。AI や LLM、説明文の自動生成、メソッド内部の呼出し解析は使用しません。

**[生成例をブラウザで開く](https://oz-coden.github.io/codedocs-csharp/)**　CodeDocs.CSharp 自身の公開 API を掲載しています。トップの `WorkspaceLoader.LoadAsync` から定義を開くか、`SolutionDocument` の **Uses** から、この型を使う宣言をたどれます。

[生成例の設定](docs/reference/codedocs.json) と [トップページの原稿](docs/reference/overview.md) も参照できます。インストール後、リポジトリのルートで次を実行すると同じ構成で生成できます。

```bash
dotnet restore CodeDocs.CSharp.sln
cd docs/reference
codedocs build
```

生成先はリポジトリ直下の `artifacts/self-public/html/index.html` です。

## 必要な環境

- ツールのビルド・実行: .NET 10 SDK
- 解析対象のビルドに必要な SDK・ワークロード・参照アセンブリ
- HTML の閲覧: 最新のブラウザ

Roslyn 5.0 を使用します。C# 13 の回帰テストを維持し、C# 14 の `field`、partial プロパティ・イベント、拡張ブロックを検証しています。新しい構文の表示範囲は [対応範囲](docs/support.md) を参照してください。解析前に対象プロジェクトの依存関係を `dotnet restore` で復元してください。MSBuild はプロジェクトの設定を評価するため、信頼できるプロジェクトを入力してください。

## ビルドとインストール

```bash
git clone https://github.com/oz-coden/codedocs-csharp.git
cd codedocs-csharp
dotnet build CodeDocs.CSharp.sln -c Release
dotnet run --project tests/CodeDocs.Tests -c Release --no-build
dotnet pack src/CodeDocs.Cli -c Release --no-build -o artifacts/packages
dotnet tool install --global CodeDocs.CSharp --version 0.1.0 --add-source ./artifacts/packages
codedocs --help
```

NuGet.org への公開は前提としていません。上記はローカルで作成したパッケージをインストールする手順です。既にインストール済みなら、`dotnet tool update --global` を使用できます。

## 使用例

```bash
# プロジェクトの依存関係を復元して HTML を生成
dotnet restore MyProject.csproj
codedocs build MyProject.csproj -o docs/api

# XML ソリューション全体の単一 Markdown
codedocs build MySolution.slnx --format markdown --single-file -o docs-md

# 複数の形式を一度に生成
codedocs build MySolution.sln --format html --format markdown --format json -o docs/api

# protected API も表示
codedocs build MyProject.csproj --visibility api
```

インストールせずに実行する場合:

```bash
dotnet restore samples/Example/Example.csproj
dotnet run --project src/CodeDocs.Cli -- build samples/Example/Example.csproj -o artifacts/example
```

入力を省略すると、カレントディレクトリ直下の `.sln` / `.slnx` / `.csproj` を検索します。候補が 1 件のときだけ自動選択します。0 件または複数ならエラーになり、親ディレクトリは検索しません。

## CLI で必要な API を読む

```sh
codedocs inspect MySolution.sln --types-only
codedocs inspect MySolution.sln --project Catalog --namespace Catalog --type Catalog.Book
codedocs inspect MySolution.sln --type Book --member Find
```

`inspect` は型と宣言メンバのシグネチャ、XML の summary を標準出力へ書きます。`--types-only` ではメンバを省略します。集計と診断は標準エラー出力に送ります。ドキュメントの生成先やロックには触れません。解析は選択した入力全体に対して実行し、表示する型やメンバだけを絞ります。

`--project` はプロジェクト名または一覧に表示されたファイルパス、`--namespace` は名前空間、`--type` は型の表示名または名前空間付きの表示名を指定します。ジェネリック型は `--type 'Repository<T>'` のように指定します。`--member` は指定した名前の宣言メンバを全オーバーロード含めて表示します。`--types-only` と併用するとそのメンバを宣言した型だけを列挙します。大文字と小文字を区別して完全一致で照合し、すべての条件を満たす型を表示します。該当する型がない場合は終了コード 3 です。

### 部分一致で検索して 1 件ずつ読む

```sh
codedocs inspect MySolution.sln --query find --limit 10 --json
codedocs inspect MySolution.sln --query find --limit 10 --offset 10 --json
```

HTML の全体検索と `inspect --query` は同じ検索式を使えます。通常の検索語は大文字と小文字を区別せず、名前、修飾名、シグネチャ、XML summary を検索します。名前の完全一致や前方一致を優先し、`Find(int)` のような引数型の指定や PascalCase の略記にも対応します。

| 検索式 | 対象 |
|---|---|
| `kind:method param:int NOT static:true` | int 引数を持つインスタンスメソッド |
| `name:/^Find(Async)?$/i (returns:User OR returns:Account)` | 名前を正規表現で指定し、戻り値の型で絞り込む |
| `summary:"display label"` | XML summary に含まれるフレーズ |
| `kind:method documented:false implicit:false` | 暗黙生成を除き、説明のないメソッドを検索 |

空白と `AND` は両方の条件を満たすことを示します。演算子の優先順位は `NOT`、`AND`、`OR` の順です。検索式全体をシェルで引用してください。詳細は [検索の仕様](docs/html-reference.md#search) を参照してください。

`inspect` では既存の完全一致条件と併用できます。型と各メンバをそれぞれ 1 件として数え、`--offset` 件をスキップしてから `--limit` 件まで返します。既定は先頭から全件です。メンバだけが一致した場合もテキストには所属型の見出しが付きます。

`--json` は標準出力に `schemaVersion`、解析状態 `state`、ページ分割前の件数 `total`、`offset`、`results` を含む JSON を返します。各結果の `id` を `codedocs inspect MySolution.sln --id '<id>'` に渡すと、オーバーロードを区別してその宣言だけを取得できます。`typeId` は所属型、`references` は宣言と XML コメントから解決できた内部参照の ID です。フィルタに一致する候補がない場合は空の結果と終了コード 3 を返します。候補がありページ範囲だけが空の場合は成功です。

`--visibility`、`--verbose`、`--on-incomplete` は両コマンドで使えます。不完全な解析では `overwrite` の場合のみ警告付きで表示し、終了コードは 2 です。

## 生成済みのAPIを調べる

`inspect` は現在のプロジェクトを読み込みます。保存済みの出力を調べる場合は次のコマンドを使います。後者は MSBuild、プロジェクトのソース、カレントディレクトリの設定を読み込みません。

```sh
codedocs build MySolution.sln --format html --format json -o docs/api
codedocs search docs/api "kind:method AND(param:Catalog.Book OR returns:Catalog.Book)" --json
codedocs show docs/api Catalog.Book --limit 5
codedocs uses docs/api Catalog.Book --json
codedocs coverage docs/api --missing
codedocs search docs/api "kind:method documented:false" --implicit exclude --limit 10 --json
codedocs diff docs/previous docs/api --json
```

| コマンド | 結果 |
|---|---|
| `search DIR QUERY` | シグネチャ、所属型、要約、ID。検索式は `inspect --query` と共通 |
| `show DIR ID` | 指定した宣言の引数・戻り値・制約・属性・XMLコメント・参照先。メンバには所属型とその説明、型にはメンバ一覧を添える |
| `uses DIR ID` | 参照する宣言を1件ずつ、参照理由とともに返す。メソッド本体は解析対象外 |
| `coverage DIR [--missing]` | 種別ごとの summary 記述数と総数。`--missing` で未記載の宣言を全件列挙。既定で暗黙生成を除外 |
| `diff OLD NEW` | ID の追加・削除と、型・引数・制約・属性などの変更を項目別に表示。同じ可視性・構成の出力で比較する |

`DIR` には生成ルート、`api.json` または `assets/lookup.json.br` を指定できます。通常は生成ルートを指定してください。JSON形式を指定するとそのデータを使います。JSONを含まない検索対応HTMLは、CLI用の圧縮索引も生成します。設定の `html.snapshot` を false にすると圧縮索引を省略します。旧形式の圧縮索引には比較に必要な属性がないため、HTML を再生成するか、保存済みの `schemaVersion: 1` の `api.json` を指定してください。記録されていない完全修飾名などは再生成が必要です。

同じ型に `Take(East.Token)` と `Take(West.Token)` がある場合、検索結果や Markdown コピーでは名前空間付きで表示します。引数型は `param:Token` で両方、`param:East.Token` で片方を検索できます。partial 宣言に複数の XML 要約があるときは空白だけのものを除き、同じ内容は 1 回だけ載せます。

`diff` は表示文字列から独立して比較します。たとえば `Read()` の戻り値が `East.Token` から `West.Token` に変わると、`valueType` に両方の型名が出ます。列挙型の基底型は両方のスナップショットに記録がある場合に比較します。引数やアクセサの属性も付与先ごとに比較し、`--json` では `before.contract` と `after.contract` に変化した項目だけを返します。XML の文章や宣言ファイルの移動だけでは変更になりません。バイナリ互換性の判定は行いません。

メソッドの利用条件が型に書かれている場合は、`show` や MCP の `show` で所属型の説明も確認できます。HTML の「Copy Markdown」は表示中のメンバを、「MD」は選んだメンバだけをコピーします。どちらにも型の宣言と説明が 1 回入ります。

`coverage` と `documented:true|false` は各宣言の `<summary>` を見ます。`<inheritdoc/>` で解決できた説明は記載済みです。空白のみ、`<remarks>` のみ、所属型にしか説明がないメンバは未記載です。`coverage --missing --json` は `detail.missing` に全件を返します。絞り込みやページ分割には `search` を使ってください。

`ID` は検索結果の `id` をそのまま渡してください。一意な完全修飾名やHTMLアンカーも使えます。オーバーロードが複数あるときはIDで指定します。`show --json` では本体を `detail` に、所属メンバを `results` に返します。`coverage` 以外の既定ページサイズは20件です。`--offset` と `--limit` で変更できます。検索が0件でも有効なページを返します。Partial の出力を読むと終了コードは2です。

`--implicit include|exclude|only` は上記5コマンドと `inspect` で使えます。通常は全件を保持します。コンパイラが補った宣言は `implicit:true`、生成ファイルに由来する宣言は `generated:true` で個別に検索できます。`kind` と `name` は検索に使える表記、`rawName` はコンパイラ上の名前です。通常の検索で使用する `param` と `returns` は表示名と完全修飾型名の両方に対応します。

### JSON 契約

保存用の [api.json](schemas/api-v1.schema.json) と、CLI・MCP の[照会結果](schemas/query-v1.schema.json)には、別々の JSON Schema を提供しています。`schemaVersion` を確認し、照会では `command` に応じて応答を解釈してください。版の扱い、必須項目、空の結果や部分解析の扱いは [JSON 契約 v1](docs/json-contract.md) にまとめています。

### 読み取り専用MCP

MCPクライアントの起動コマンドに `codedocs`、引数に `["mcp", "/absolute/path/to/docs/api"]` を指定してください。stdioで動作し、起動時に選んだ出力を1回読み込みます。更新を反映するには再起動してください。

利用できるツールは `search`（query）、`show`（id）、`uses`（id）です。いずれも `offset`、`limit`（1〜100、既定20）、`includeImplicit`（既定false）を受け取ります。プロジェクトのビルド、外部通信、書き込み、別のファイルの指定は行いません。XMLコメントを含む情報をクライアントに渡すので、共有してよい可視性の出力を選んでください。

## build オプション

| オプション | 意味 |
| --- | --- |
| `-o`, `--output <directory>` | 出力先。既定は `docs/api` |
| `--format <html\|markdown\|json>` | 出力形式。複数回指定可能。既定は HTML |
| `--visibility <public\|api\|non-private\|all>` | 出力する可視性。既定は `public` |
| `--framework TFM` | MSBuild の TargetFramework を明示（例 `net10.0`）。inspect でも使用可 |
| `--configuration NAME` | MSBuild の Configuration を明示（例 `Release`）。inspect でも使用可 |
| `--single-file` | Markdown を `api.md` 1 ファイルに出力 |
| `--on-incomplete <keep-existing\|overwrite\|fail>` | 不完全な Compilation の扱い |
| `--clean` | CodeDocs が管理していない既存の出力ディレクトリも置換 |
| `--multi-file` | Markdown を複数ファイルに分ける |
| `--search`, `--no-search` | HTML の検索を有効化・無効化 |
| `--show-declaration-files`, `--hide-declaration-files` | HTML と Markdown の宣言元表示を切り替える |
| `--verbose` | 警告を含む診断の詳細を表示 |
| `--help`, `--version` | ヘルプ、バージョン |

`--single-file` には Markdown 形式の指定が必要です。出力は常に完全なスナップショットで、削除済みの型・メンバの古いファイルを残しません。`--clean` がなくても、以前 CodeDocs が生成したディレクトリは置換されます。

出力先には専用ディレクトリを指定してください。`.codedocs-output.json` は生成先の管理情報です。`markerVersion` が 1 以外または未指定の場合は `--clean` でも置換できません。別の出力先を選択してください。入力ファイルのあるディレクトリやその祖先、ソースファイルを含むディレクトリ、シンボリックリンク経由の出力先は置換しません。

### 可視性

| 値 | 対象 |
| --- | --- |
| `public` | 外部アセンブリから実効的に public な API |
| `api` | public と、protected / protected internal の継承者向け API |
| `non-private` | internal、private protected を含み、private と file ローカル型を除外 |
| `all` | private、file ローカル型も含む |

包含型の可視性も考慮します。`internal class` 内の `public` メンバは `public` モードには現れません。可視なインターフェイスの明示的実装は独立カテゴリに表示します。

## 設定ファイル

カレントディレクトリの `codedocs.json` を読み込みます。

```json
{
  "input": "./MySolution.sln",
  "output": "./docs/api",
  "formats": ["html", "markdown"],
  "visibility": "public",
  "analysis": { "onIncomplete": "keep-existing" },
  "html": {
    "search": true,
    "snapshot": true,
    "density": "standard",
    "theme": "system",
    "sidebarWidth": 260,
    "wrap": true,
    "preview": true,
    "pages": ["tree", "index", "obsolete", "constants", "extensions", "attributes", "uses", "help"]
  },
  "markdown": { "singleFile": false },
  "source": { "showDeclarationFiles": true }
}
```

優先順位は「組込みの既定値 < 設定ファイル < CLI 引数」です。CLI の `--format` は設定ファイルの形式一覧を置き換えます。設定内の相対パスもカレントディレクトリ基準です。未知の設定キーや不正な値はエラーになります。

分析設定の `analysis.framework` と `analysis.configuration` は省略するとSDKの既定に従います。対象がサポートする構成を指定してください。複数の構成を比較するときは別の出力先に生成します。

### HTML の閲覧設定

`density` は `compact` / `standard` / `comfortable`、`theme` は `system` / `light` / `dark`、`sidebarWidth` は 200〜480px です。`wrap` はコードの折り返しを指定します。閲覧者は設定メニューから表示を変更できます。保存先はブラウザ内です。ローカルファイルでの保存やページ間の共有はブラウザに依存します。

`preview: false` はプレビュー用データの生成を省略します。`pages` は補助ページの一覧です。空配列にすると補助ページを生成しません。`index` はアルファベット順の索引を指します。トップページは常に生成されます。

原稿は出力ディレクトリの外に置いてください。設定で指定した原稿が出力の置換で失われる場合は、`--clean` を指定しても拒否します。概要文を追加する場合は、次のような `documentation` オブジェクトを設定に追加してください。各項目は省略できます。

```json
{
  "documentation": {
    "overview": "docs/overview.md",
    "projects": { "Catalog": "docs/catalog.md" },
    "namespaces": { "Catalog.Models": "docs/models.md" }
  }
}
```

見出し、段落、箇条書き、コード、太字、HTTP(S) リンクに対応します。`{@link Catalog.Models.Book}` は参照先が一意に決まる場合だけ内部リンクになります。HTML タグはテキストとして表示されます。

## 出力

単一形式なら指定した出力先に直接生成します。複数形式なら `html/`、`markdown/`、`json/` に分かれます。

- HTML: `index.html`、`projects/`、`namespaces/`、`types/`、`assets/`、`search-index.json`
- Markdown: `README.md`、`namespaces/`、`types/`
- 単一 Markdown: `api.md`
- JSON: `api.json`（`schemaVersion: 1`）。`declaration` はシンボルの宣言を表し、`declarations` の各要素は `file`、`line`、`generated` のみを保持します。

HTML は `index.html` を直接開いて閲覧できます。検索、プレビュー、Explorer のデータは必要になった時点でローカルから読み込みます。JavaScript が無効でもページ間の移動、宣言と XML コメントの閲覧ができます。

- `/` で全体検索、`.` でサイドバー内を検索できます。Contents はページ内目次、Explorer はプロジェクト別の型一覧です。
- 型ページの Copy Markdown で表示中の宣言を、詳細の MD で1件の宣言をコピーできます。Filters の Origin で暗黙生成を絞り込めます。
- 型ページではメンバの一覧と詳細を連動して絞り込めます。オーバーロードごとに個別リンクがあり、目次から移動すると絞り込み対象外のメンバも一時的に表示されます。
- 内部リンクにカーソルを合わせるか、フォーカスして `Alt+Enter` を押すと宣言をプレビューできます。Uses は型を参照する宣言を用途別に表示します。メソッド本体の呼び出し関係は解析しません。

Markdown のシグネチャは C# のコードブロックで表示し、その直後に内部参照へのリンクを表示します。単一ファイルでも明示的なアンカーで型・メンバ間のリンクを維持します。

## 解析対象

class / struct / readonly・ref struct / record / record struct / interface / enum / delegate / nested type と、constructor・primary constructor・method・property・indexer・field・event・operator・conversion・明示的インターフェイス実装を扱います。

nullable、dynamic、名前付き tuple、ポインタ、ref / in / out、params、既定値、init、accessor の可視性、ジェネリック制約・変性、属性を保持します。partial 宣言は型として統合し、宣言元の情報も残します。Compilation に含まれる生成コードや record の生成 API を暗黙に除外しません。

C# 14 の拡張ブロックは、定義した静的クラスのページから参照できます。拡張プロパティと演算子はそれぞれの分類を維持します。Extension Members には従来の拡張メソッドとブロックで追加したメンバが並びます。record の位置パラメーターに書いた `<param>` も、コンパイラが対応するプロパティに付与した説明として読めます。

内部リンクは解析対象に含まれるシンボルだけに生成します。参照先が複数あり特定できない場合はリンクを省略し、`CDREF001`（メタデータ）または `CDREF002`（XML の cref）を報告します。BCL や NuGet の型は表示しますが、外部 URL を推測しません。継承メンバは元のメンバへの参照として表示します。

XML Documentation は summary / remarks / param / typeparam / returns / exception / example / value / see / seealso / inheritdoc と、code / c / para / list を扱います。明示的な cref、override、インターフェイス実装から `inheritdoc` を解決し、XPath `path` による部分選択にも対応します。継承した param / typeparam とそのインライン参照は、引数の位置に従って継承先の名前へ対応付けます。ローカルの説明を優先し、不正な XPath・空の選択・循環は警告として元の記述を保持します。表形式の XML list は HTML / Markdown の表へ出力します。コメントがなければ説明文を生成しません。

## 不完全な解析と出力保護

| 状態 | 意味 |
| --- | --- |
| Success | Compilation にエラーなし |
| Partial | Compilation は取得できたがコンパイルエラーあり |
| Fatal | プロジェクトのロード失敗など |

Partial の既定ポリシー `keep-existing` は診断を表示し、既存出力を変更しません。`overwrite` は警告付きで生成し、`fail` は生成失敗として扱います。Fatal ではポリシーに関係なく正式出力を変更しません。

生成先と同じ親ディレクトリに一時成果物を作り、検証後にディレクトリを置換します。置換中の失敗では元のディレクトリを復元します。出力先ごとのロックで同時更新を防ぎます。ロックファイルは出力先の隣に残ります。2 回のディレクトリ移動の間には短い非存在期間があり、電源断を含む完全な原子性は保証しません。

| 終了コード | 意味 |
| --- | --- |
| 0 | 完全成功 |
| 1 | 致命的なロード・実行・入出力エラー |
| 2 | 不完全な解析。overwrite による生成後も 2 |
| 3 | CLI 引数・設定の誤り |

## 開発

```bash
dotnet build CodeDocs.CSharp.sln -c Release
dotnet run --project tests/CodeDocs.Tests -c Release --no-build
```

テストランナーは解析、可視性、識別子、XML、出力の決定性、内部リンク、安全な置換、設定、MSBuild 読込、不完全な解析のポリシーを検証します。プロセス間通信を利用できない環境では `--unit-only` をテストランナーに指定し、MSBuild 統合テストだけを明示的に除外できます。CI は Linux・Windows の両方で全テストを実行します。

JSON には表示文字列に加え、属性引数の型付き定数・配列・typeof、tuple 要素名、配列の次元、ポインタと関数ポインタの構造、型引数の識別情報、ジェネリック制約、XML ノードと継承元情報を保持します。delegate の引数・戻り値、accessor の引数、アセンブリ・モジュールの属性も対象です。自動プロパティ・field-like event・record の positional property の backing field に適用した属性は、対応するメンバの属性として `field:` ターゲット付きで保持・表示します。backing field 自体を公開フィールドとして追加することはありません。

設計と現在の制約は [architecture](docs/architecture.md) と [limitations](docs/limitations.md) を参照してください。
