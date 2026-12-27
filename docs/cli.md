# CLI で API を調べる

[README の同梱サンプル](../README.md)を生成した状態で、リポジトリのルートから試せます。ツールをインストールしていない場合は、各コマンドの `codedocs` を `dotnet run -c Release --project src/CodeDocs.Cli --` に置き換えてください。

| 知りたいこと | コマンド | 入力 |
| --- | --- | --- |
| 現在のコードにある宣言 | `inspect` | ソリューション、プロジェクト |
| 条件に合う宣言と ID | `search` | 生成済みの文書 |
| 引数、戻り値、制約、所属型の説明 | `show` | 生成済みの文書と宣言の ID |
| その型やメンバを参照する宣言 | `uses` | 生成済みの文書と宣言の ID |
| XML の説明が足りない箇所 | `coverage` | 生成済みの文書 |
| バージョン間で変わった API | `diff` | 変更前と変更後の文書 |

文書を生成するには [build と設定](configuration.md) を、クライアントから検索するには [MCP](mcp.md) を参照してください。

## ソースから今の宣言を読む

```sh
codedocs inspect samples/Example/Example.csproj --types-only
codedocs inspect samples/Example/Example.csproj --type 'Example.Repository<T>' --member FindAsync
codedocs inspect samples/Example/Example.csproj --query 'kind:method param:int' --limit 5 --json
```

`inspect` は入力全体を解析してから表示する宣言を選びます。ファイルを生成せず、標準出力には結果、標準エラーには集計と診断を出します。型が一致した場合とメンバが一致した場合はそれぞれ 1 件です。テキストでメンバだけを表示した場合も、所属型とその説明が見出しに付きます。

| オプション | 選び方 |
| --- | --- |
| `--project` | プロジェクト名または一覧に出たプロジェクトファイルのパス |
| `--namespace` | 名前空間の完全一致。子の名前空間は含まない |
| `--type` | 型の表示名または名前空間付きの表示名。例は `'Repository<T>'` |
| `--member` | メンバ名が一致する全オーバーロード |
| `--types-only` | 型だけを表示。`--member` と併用すると、その名前のメンバを宣言した型だけを表示 |
| `--id` | `--json` の `results[].id` と一致する 1 宣言 |
| `--query` | [検索式](html-reference.md#search)を使って、名前や説明の部分一致、型、属性などで選択 |

各条件は AND で結合します。名前や ID を直接指定するオプションは大文字と小文字を区別します。たとえば `--member Find` では `FindAsync` が見つかりません。部分一致には `--query 'name:Find'` を使います。

## 生成済みの文書から 1 件を深掘りする

```sh
codedocs search artifacts/example 'kind:method name:FindAsync' --json
codedocs show artifacts/example 'Example.Repository<T>.FindAsync'
codedocs uses artifacts/example Example.User --implicit exclude
```

1. `search` の `results` でシグネチャと要約を確認します。この例では `FindAsync(int id)` の 1 件が見つかります。
2. `show` で所属型の説明と、引数 `id`、戻り値のタプルを確認します。`--json` では `detail.symbol` と `detail.declaringType` に別々の説明が入ります。型を指定すると `results` に所属メンバが並びます。
3. `uses` で `User` の参照元をたどります。`FindAsync` の戻り値や `TryGet` の引数が対象です。XML コメントからの参照も含みます。メソッド本体での呼び出しは対象外です。

一意な名前空間付きの表示名や HTML アンカー（先頭の `#` を除く）でも指定できます。同名の型やオーバーロードが複数ある場合は、JSON を解析して得た `id` の値をそのまま使います。ID にはシェルが解釈する記号が含まれるので、手入力するときは単一引用符で囲みます。

PowerShell では次のように、最初の結果の ID を渡せます。

```powershell
$hits = codedocs search artifacts/example 'kind:method name:FindAsync' --json | ConvertFrom-Json
if ($hits.total -eq 1) {
    codedocs show artifacts/example ($hits.results[0].id)
}
```

### どのファイルを渡せばよいか

オフライン照会と `mcp` は、保存済みの解析結果（スナップショット）を読みます。ソースや MSBuild、カレントディレクトリの `codedocs.json` は読みません。コードの更新を反映するには再生成します。

通常は生成ルートを指定します。ディレクトリの中を次の順に調べ、最初に見つかったファイルを使います。ファイル自体も指定できます。

1. `api.json`
2. `json/api.json`
3. `assets/lookup.json.br`
4. `html/assets/lookup.json.br`

HTML と JSON を同時に生成した場合、検索用の圧縮索引は省略されます。例の `artifacts/example/html` だけを渡すと読み込めません。`artifacts/example` または `artifacts/example/json/api.json` を渡してください。Markdown やブラウザ用の `search-index.json` は照会に使えません。

## XML コメントの記載状況を見る

```sh
codedocs coverage artifacts/example
codedocs coverage artifacts/example --missing --json
codedocs search artifacts/example 'kind:method documented:false' --implicit exclude --limit 5
```

`coverage` は種別ごとに説明のある件数と総数を表示します。`--missing` を付けると未記載の宣言をすべて列挙します。JSON の `detail.missing` も全件です。件数や対象を絞るには 3 行目のように検索します。

判定には各宣言の空でない `<summary>` を使います。`<inheritdoc/>` で解決した説明を含みます。空白のみ、`<remarks>` のみ、所属型だけに説明があるメンバは未記載です。未記載がある場合も正常に集計できれば成功です。CI で判定する場合は、`state` を確認したうえで `detail.documented` と `detail.count` を比較します。

## 変更前後の API を比較する

```sh
codedocs build samples/Example/Example.csproj --format json -o artifacts/before
# ここで対象のソースを変更する
codedocs build samples/Example/Example.csproj --format json -o artifacts/after
codedocs diff artifacts/before artifacts/after --json
```

同じプロジェクト配置、可視性、対象フレームワーク、ビルド構成で比較します。依存関係が変わった場合は再度 `dotnet restore` を実行します。

たとえば [Api.cs](../samples/Example/Api.cs) の `Status : byte` を `Status : long` にすると、列挙値が同じでも `changed` として `enumUnderlyingType` の変更が出ます。古い生成物にこの項目がない場合、基底型の比較には両方の再生成が必要です。

- ID の追加は `added`、削除は `removed` です。名前や引数型によって ID が変わると、削除と追加の組になります。
- 同じ ID で戻り値、制約、属性などが変わると `changed` になります。`before.contract` と `after.contract` に変化した項目だけが入ります。
- 説明文や宣言位置だけの変更は対象外です。差分の有無は `total` で確認します。バイナリ互換性は判定しません。

## 件数と終了コード

| 指定 | 動作 |
| --- | --- |
| `--limit N` / `--offset N` | `--limit` は上限（1 以上）、`--offset` は先頭から飛ばす件数（0 以上）。`inspect` は既定で全件、`search`・`show`・`uses`・`diff` は 20 件。`coverage` では使えない |
| `--implicit include` / `exclude` / `only` | コンパイラが補った宣言を含める、除外する、それだけにする。`coverage` は既定で除外、他の照会と `inspect` は既定で含める。`show` では所属メンバの一覧に適用 |
| `--json` | [照会用 JSON](json-contract.md)を標準出力に出す。`total` はページ分割前の件数 |

完全な解析結果で `search` が 0 件なら終了コードは 0 です。`inspect` の名前・ID・検索式の条件に該当する宣言がない場合や、`show`・`uses` で対象を特定できない場合は 3 です。該当する宣言があり、`--offset` が件数以上なら空のページを返します。部分解析の場合は[終了コードと出力の扱い](configuration.md#終了コード)も確認してください。
