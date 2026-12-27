# ドキュメントの生成と設定

[README](../README.md) · [CLI で調べる](cli.md) · [解析の対応範囲](support.md)

## 入力と出力

`codedocs build` は 1 回の解析結果から、指定した形式をまとめて生成します。まず依存関係を復元します。次の例はリポジトリのルートから試せます。

```sh
dotnet restore samples/Example/Example.csproj
codedocs build samples/Example/Example.csproj -o artifacts/site
codedocs build samples/Example/Example.csproj --format markdown --single-file -o artifacts/share
codedocs build samples/Example/Example.csproj --format html --format json -o artifacts/combined
```

| 上の例 | 入口 |
| --- | --- |
| HTML 単独 | `artifacts/site/index.html` |
| 単一 Markdown | `artifacts/share/api.md` |
| HTML と JSON | `artifacts/combined/html/index.html` と `artifacts/combined/json/api.json` |

1 形式なら出力先に直接、複数形式なら `html/`、`markdown/`、`json/` に分けて出力します。複数ファイルの Markdown は `README.md` が入口です。`--single-file` は Markdown にだけ作用します。

`build` と `inspect` は作業ディレクトリ直下の `codedocs.json` を読みます。コマンドラインの指定が設定ファイルに優先し、残りは既定値を使います。入力と出力、原稿の相対パスは作業ディレクトリ基準です。

入力をどちらにも指定しない場合、作業ディレクトリ直下の `.sln`、`.slnx`、`.csproj` が合計 1 件ならそのファイルを選びます。0 件または複数なら、入力パスを明示してください。親子のディレクトリは探索しません。

## codedocs.json

以下は、同梱サンプルから HTML と単一 Markdown を生成する例です。リポジトリ直下の `codedocs.json` に保存して `codedocs build` を実行します。既存の設定がある場合は必要な項目だけ取り込んでください。

```json
{
  "input": "samples/Example/Example.csproj",
  "output": "artifacts/guide",
  "formats": ["html", "markdown"],
  "visibility": "public",
  "analysis": { "onIncomplete": "keep-existing" },
  "html": { "density": "compact", "theme": "system" },
  "markdown": { "singleFile": true },
  "source": { "showDeclarationFiles": false }
}
```

未知のキーや指定範囲外の値はエラーです。`--format` を指定すると設定の形式一覧を置き換えます。上の設定を一時的に HTML だけにするには、`singleFile` も解除して `codedocs build --format html --multi-file -o artifacts/site` とします。

### 解析条件

| 引数 | 設定キー | 既定値・用途 |
| --- | --- | --- |
| 入力パス | `input` | 自動選択。プロジェクトまたはソリューションを 1 件 |
| `--visibility` | `visibility` | `public`。下表を参照 |
| `--framework` | `analysis.framework` | SDK の選択に従う。例は `net10.0` |
| `--configuration` | `analysis.configuration` | SDK の選択に従う。例は `Release` |
| `--on-incomplete` | `analysis.onIncomplete` | `keep-existing`。コンパイルエラー時の扱い |
| `--verbose` | CLI のみ | 警告を含む詳細な診断を表示 |

`build` と `inspect` で共通です。複数の構成を比較する場合は、構成ごとに出力先を変えて実行します。

| 可視性 | 掲載する宣言 |
| --- | --- |
| `public` | 外部から公開されている API |
| `api` | 上記に加えて `protected`、`protected internal` |
| `non-private` | さらに `internal`、`private protected` を含む。ファイルローカル型は除外 |
| `all` | `private`、ファイルローカル型を含む |

包含型も判定します。たとえば `internal` 型の `public` メンバは `public` 設定では掲載しません。可視なインターフェイスの明示的な実装は独立した分類で掲載します。

### build の出力オプション

| 引数 | 設定キー | 既定値・用途 |
| --- | --- | --- |
| `-o`、`--output` | `output` | `docs/api`。専用の生成先 |
| `--format` | `formats` | `["html"]`。`html`、`markdown`、`json` を繰り返し指定可能 |
| `--single-file` / `--multi-file` | `markdown.singleFile` | `false`。有効にするには Markdown 形式が必要 |
| `--search` / `--no-search` | `html.search` | `true`。[全体検索](html-reference.md#search)とその索引 |
| `--show-declaration-files` / `--hide-declaration-files` | `source.showDeclarationFiles` | `true`。HTML と Markdown の宣言元表示 |
| `--clean` | CLI のみ | 管理外の空でないディレクトリも置換可能にする |

**共有前に出力形式と中身を確認してください。** 宣言元を非表示にしても、JSON にはファイル名・行番号や診断が残ります。`public` でも説明文、属性、既定値などに含まれる情報は掲載されます。ブラウザのフィルタは閲覧用で、生成済みのデータを削除しません。

### HTML の閲覧設定

| 設定キー | 既定値 | 選択肢・効果 |
| --- | --- | --- |
| `html.density` | `standard` | `compact`、`standard`、`comfortable` |
| `html.theme` | `system` | `system`、`light`、`dark` |
| `html.sidebarWidth` | `260` | 200〜480 ピクセル |
| `html.wrap` | `true` | コードの折り返し |
| `html.preview` | `true` | 内部リンクのプレビュー |
| `html.snapshot` | `true` | 検索付き HTML を JSON なしで生成するとき、CLI・MCP 用の圧縮索引を併せて生成 |
| `html.pages` | 下記の全項目 | 補助ページの配列。空配列で省略 |

`pages` には `tree`、`index`、`obsolete`、`constants`、`extensions`、`attributes`、`uses`、`help` を指定できます。内容が空の索引は省略される場合があります。`index` はアルファベット順の索引です。トップページの `index.html` は常に生成されます。

### HTML に手書きの説明を添える

`documentation` の各項目には、事前に用意した Markdown ファイルを指定します。次は [公開サンプルの設定](reference/codedocs.json)から項目を抜粋した例です。パスは `docs/reference` で実行する場合のものです。

```json
{
  "documentation": {
    "overview": "overview.md",
    "projects": { "CodeDocs.Analysis": "analysis.md" },
    "namespaces": { "CodeDocs.Model": "model.md" }
  }
}
```

プロジェクトはファイルパスまたは名前、名前空間は完全な名前で指定します。見出し、段落、`- ` で始まる箇条書き、コード、太字、HTTP(S) リンクを使えます。たとえば [原稿](reference/overview.md)の `{@link WorkspaceLoader.LoadAsync}` は対象が一意に決まると内部リンクになります。HTML タグは文字として表示されます。

## 出力を更新するときの注意

**生成先に残したいファイルを置かないでください。** 毎回、新しい出力全体を一時ディレクトリで生成・検証してから置き換えます。前回の生成後に手で加えたファイルや、今回選ばなかった形式も残りません。

- 新しいディレクトリ、空のディレクトリ、有効な `.codedocs-output.json` がある生成先を使えます。管理外の場所を指定した場合は、まず別の出力先を選んでください。
- `--clean` は管理外の内容を削除してよい場合だけ使います。不正な管理ファイル、入力や原稿を含む出力先、C# ソース・プロジェクト・ソリューション・`.git` を含む場所、シンボリックリンク経由の場所などは保護されます。
- 更新中は生成先の隣にあるロックファイルを使います。ファイルは処理が終わっても残ります。置換の途中には生成先が一瞬存在しない期間があります。電源断を含むすべての障害からの復旧は保証されません。

## 終了コード

| コード | 意味 | 確認すること |
| --- | --- | --- |
| 0 | 正常終了 | 差分や未記載の有無は結果の件数で判定 |
| 1 | ロード失敗、入出力エラー、キャンセルなど | 依存関係、SDK、権限を確認。`build` は致命的な解析失敗で既存出力を更新しない |
| 2 | 部分解析（`Partial`） | コンパイルエラーを確認。生成済みデータの照会でも返る |
| 3 | 引数・設定・検索式・照会対象などの問題 | `codedocs --help` と標準エラーを確認。[検索結果が空の場合](cli.md#件数と終了コード)も参照 |

コンパイル結果は取得できてもエラーがある場合、既定の `keep-existing` は既存出力を維持し、`fail` は生成失敗の診断を出します。どちらも新しい文書や `inspect` の結果を出さずに 2 を返します。`overwrite` だけが不完全な結果の生成・表示を許可し、この場合も終了コードは 2 です。

部分解析を試すなら、公開用とは別の場所に出力してください。部分解析で見つからない宣言が、実際に削除されたとは限りません。

```sh
codedocs build samples/Example/Example.csproj --on-incomplete overwrite --verbose -o artifacts/diagnostic
```
