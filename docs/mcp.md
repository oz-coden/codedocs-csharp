# 生成済みの API を MCP で読む

CodeDocs.CSharp は、保存しておいた文書を検索する読み取り専用の MCP サーバーとして使えます。クライアントがローカルの `codedocs` を起動し、標準入出力（stdio）で問い合わせます。サーバーはモデルや API キーを必要としません。

1 回だけ調べたい場合は [CLI の検索](cli.md) をそのまま使えます。チャットに 1 メソッドだけ渡す場合は、[HTML の MD ボタン](html-reference.md)でもコピーできます。

## 接続前の確認

[同梱サンプルの生成とインストール](../README.md)を済ませて、リポジトリのルートで次を実行します。

```sh
codedocs search artifacts/example 'kind:method name:FindAsync' --limit 1 --json
```

`state` が `Success` で、`results` に `FindAsync` があれば、このディレクトリを使えます。自分のプロジェクトでは、共有できる範囲を[可視性設定](configuration.md)で選んでから生成してください。

## クライアントに登録する

起動コマンドと引数を指定できる stdio 対応クライアントを使います。次は `mcpServers` 形式の設定例です。クライアントごとに設定の格納場所や外側のキーが異なります。

```json
{
  "mcpServers": {
    "codedocs": {
      "command": "codedocs",
      "args": ["mcp", "/absolute/path/to/codedocs-csharp/artifacts/example"]
    }
  }
}
```

- 2 番目の引数を実際の生成ルートの絶対パスに変えます。Windows の例は `C:/work/codedocs-csharp/artifacts/example` です。空白を含む場合も 1 個の引数です。
- コマンドが見つからない場合は、PowerShell の `(Get-Command codedocs).Source` または Bash の `command -v codedocs` で実行ファイルを確認し、その絶対パスを `command` に設定します。
- 文書は起動時に 1 回読み込まれます。再生成後はクライアントからサーバーを再起動します。別の文書を同時に使う場合は、登録名とパスを変えてもう 1 件追加します。

## 使う順番

クライアントからの質問例です。

> Example の FindAsync を探して、どの型が提供しているか、引数と戻り値は何かを説明して。続けて、User を引数に取るほかの宣言も調べて。説明は宣言と XML コメントで確認できる内容に限って。

| ツール | 引数の例 | 確認する内容 |
| --- | --- | --- |
| `search` | `{"query":"kind:method name:FindAsync","limit":5}` | 候補のシグネチャと `results[].id` |
| `show` | `{"id":"Example.Repository<T>.FindAsync"}` | `detail.declaringType` に所属型、`detail.parameters` に引数、`detail.documentation` に説明 |
| `uses` | `{"id":"Example.User"}` | 参照元ごとの `reasons`。例では `TryGet` が `Parameter` に該当 |

`show` と `uses` には一意な修飾名か、検索で得た正確な ID を渡します。複数のオーバーロードがあればシグネチャで選んで ID を渡します。`uses` は宣言と XML 内の参照をたどります。メソッド本体を読んだり、クライアントの要求で別のパスを開いたりはしません。

## クライアント実装とトラブル対応

- MCP のプロトコル版は `2025-06-18` です。初期化後の `tools/list` で上の 3 件が返ります。ターミナルで `codedocs mcp` にパスを付けて実行すると、初期化メッセージを待つのでプロンプトは表示されません。
- 各ツールで `offset`（既定 0）、`limit`（1〜100、既定 20）、`includeImplicit`（既定 `false`）を指定できます。CLI の通常検索と件数が違う場合は `--implicit exclude` で比較してください。
- 成功時は `result.content[0].text` 内の文字列を [JSON として解析](json-contract.md)します。`state` が `Partial` の場合は結果に欠落があり得ます。JSON-RPC の `error` またはツールの `isError` がある場合は、先にエラー内容を確認します。
- `No snapshot found` と出たら、[読み込み可能なファイル](cli.md#どのファイルを渡せばよいか)を確認します。HTML と JSON を同時に生成した場合は、両方がある親ディレクトリを指定します。

サーバーはローカルの文書だけを読みます。応答には XML コメントや属性も含まれます。外部のモデルを使うクライアントでは、そのクライアントの設定に従って応答が外部に送信される場合があります。
