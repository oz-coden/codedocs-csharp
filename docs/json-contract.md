# JSON 契約 v1

[CLI の使用例](cli.md) · [MCP の接続と応答](mcp.md) · [生成設定](configuration.md)

## データの種類

| 出力 | 検証に使う JSON Schema (Draft 2020-12) |
|---|---|
| `build --format json` が生成する `api.json` | [api-v1.schema.json](../schemas/api-v1.schema.json) |
| `inspect`、`search`、`show`、`uses`、`coverage`、`diff` の `--json` | [query-v1.schema.json](../schemas/query-v1.schema.json) |
| MCP の各ツールが成功時に返す `content[0].text` 内の JSON | [query-v1.schema.json](../schemas/query-v1.schema.json) |

スキーマはリポジトリの `schemas/` に保存している。参照はファイル内で完結する。HTML の検索索引、圧縮したオフライン索引、出力ディレクトリの管理ファイルは内部形式で、独立に変更される。

## 版の扱い

- 読み込み時は最初に整数の `schemaVersion` を調べる。未対応の版を受け取ったら処理を停止する。スナップショットと応答は別の契約で、各々の初版は 1。生成ツールの版とは別に管理する。
- v1 の既存の必須フィールドは削除せず、名称、型、null 許容性、意味を維持する。これらの変更、新しい必須フィールドの導入、列挙した値の非互換変更には新しい版を使う。
- 同じ版では省略可能なフィールドを追加できる。読み手は未認識のフィールドを無視する。種別や診断コードなど、スキーマ上で列挙していない文字列は拡張可能。プロパティの列挙順には依存しない。
- 正式化前の試験出力でも `schemaVersion` に 1 を使っていた。これらには新しいフィールドが欠けている場合がある。契約に基づいて検証する場合は再生成する。CLI の読込時にはバージョンや参照の整合性など利用に必要な条件を検査する。完全な構造検証には上記スキーマを使う。

## スナップショット

`state` は解析状態を表す。`Success` でも警告はあり得る。`Partial` では一部の宣言が欠けるため、差分を API の削除と断定できない。`Fatal` はモデルの状態として存在するが、CLI は出力を更新しない。ツールが読み込むファイルは信頼できるものに限る。

`types[].id` と `members[].id` はプロジェクトとオーバーロードを区別する。ID は分解せずそのまま次の要求に渡す。名前、プロジェクトパス、シグネチャなどが変わると ID も変わり得る。`anchor` は HTML 内の参照に使う。`declaration` の各要素の `text` を順に連結すれば表示用の宣言を復元できる。外部型などで `targetId` が null でも表示文字列は利用できる。

型の任意フィールド `enumUnderlyingType` は列挙型の基底となる整数型を保持する。C# の列挙型宣言で基底型を省略すると `System.Int32` が記録され、列挙型以外では null となる。旧版の JSON にフィールド自体がない場合、基底型は不明として扱う。`diff` は両方に基底の整数型が記録されている場合に比較する。

メンバの任意フィールド `usesQualifiedNames` は、同じ型内のオーバーロードを区別するために宣言を名前空間で修飾した場合に true となる。これにより同じ API の表示が変わっても ID は変わらない。既存 HTML の表示更新には再生成が必要になる。

`documentation.rawXml` はコンパイラが提供した XML、`xml` は展開後の XML。`sections` は展開後の構造を持つ。説明のない宣言の summary は空として扱う。浮動小数点の特殊値は文字列で表現する。

`declarations[]` の各要素は宣言位置の `file`、`line`、`generated` を持つ。`--hide-declaration-files` は HTML と Markdown の表示設定で、JSON の項目は変わらない。構造化した型参照にはタプル要素名、配列の次元、ポインタや関数ポインタの構成要素、型引数の情報が含まれる。属性引数は型と値を保持する。列挙値では同じ数値の複数の名前を区別できない場合がある。

## コマンド応答

`command` で結果の種類を判別する。`total` はページ分割前の件数、`offset` は読み飛ばした件数の指定値。`results` が空でも `total` が正の場合がある。

| command | detail | results の各要素 |
|---|---|---|
| inspect | なし | 現在の解析結果の宣言と参照先 ID |
| search | null | 宣言の ID、名前、型、所属、シグネチャ、要約 |
| show | 対象の宣言、引数、制約、属性、文書、参照先 ID | 対象型のメンバ。メンバの照会では空配列 |
| uses | 対象の宣言 | 参照元の宣言と参照理由 |
| coverage | 全体の記載数と対象数 | 種別別の記載数と対象数 |
| diff | 比較先の入力と解析条件 | added、removed、changed の種別と変更前後の宣言 |

メンバの `show` では `detail.declaringType` が所属型の検索結果を持ち、型自身の照会では null になる。`inspect` の各メンバには `declaringTypeSummary`、型には同じキーで null を返す。宣言自身の `summary` は所属型の説明と区別する。

`coverage --missing` は `detail.missing` に検索結果と同じ形式で未記載の宣言を列挙する。該当する宣言がない場合は空配列になる。オプションを省略した場合、このキーを出力しない。`total` は種別ごとの集計行数を表す。これらの追加フィールドは v1 の旧出力には含まれない。

`inspect` の `results[].references` と `show` の `detail.references` は、同じ解析結果であれば同じ参照先 ID を返す。属性の型と引数、型引数の制約、宣言と XML コメントから解決した内部参照を含む。

メンバの `show` の `parameters[].fullType` は完全修飾型名を保持する。引数・型パラメータ・アクセサの属性は、たとえば `parameter[0].symbol` のような付与先を添えて `detail.attributes` に並ぶ。添字は 0 から数える。

`diff` の `changed` 行の `before.contract` と `after.contract` は同じキー集合を持ち、変更された項目のみを含む。値は文字列で、片側にない項目は null になる。たとえば戻り値・宣言型は `valueType`、先頭の引数に付いた属性は `parameter[0].attribute.symbol[0]`、getter に付いた属性は `accessor.PropertyGet.attribute.symbol[0]` に現れる。属性は付与先ごとに型名と引数を正規化して比較する。これらの項目は表示・診断用で、属性の添字は永続 ID ではない。`added` と `removed` の行には差分項目を付けない。

圧縮索引 `assets/lookup.json.br` は HTML 用の内部形式で、公開 JSON の版とは独立している。索引 v2 は比較に必要な宣言情報を保持する。v1 の圧縮索引は HTML の再生成が必要となる。公開形式の `api.json` からは読み込み時に索引を再構成する。

失敗時は CLI の終了コードと標準エラー、MCP のエラー応答を確認する。部分解析では終了コード 2 と有効な JSON を同時に返す場合がある。
