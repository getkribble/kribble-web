---
description: Add your own content blocks to a server
order: 6
---

# Custom blocks

In addition to the [built-in blocks](https://github.com/getkribble/kribble-blocks/blob/main/docs/blocks.md), such as tabs and steps, you can add your own. To create one, see [Writing a block](https://github.com/getkribble/kribble-blocks/blob/main/docs/writing-a-block.md). The [timeline](https://github.com/getkribble/kribble-blocks/tree/main/examples/timeline) is a complete example.

> [!WARNING]
> Only add blocks that you trust. Their code runs on the server and in the browser of every reader. The files of a block can be downloaded by anyone who can access the server.

## Add a block

1. Create a directory with a separate folder for each block:

   ```file-tree
   blocks/
     timeline/
       block.js
       styles.css
       behaviour.js
   ```

2. Set `BlocksFolder` in the [server configuration](installation.md#configuration) to the path of this directory. With Docker, mount the directory and set the environment variable: `-v ./blocks:/blocks -e BlocksFolder=/blocks`
3. Restart the server. A restart is also required after every change to a block.

The blocks are then available in the web app, in Word documents and to AI agents. Published sites use them after the next time they are published. To use them with the command line or in an editor, run [`kribble blocks install`](command-line.md#install-custom-blocks).

If a block isn't available, its content is displayed without formatting and the page contains a warning.

## Troubleshooting

| Problem | Solution |
| --- | --- |
| The block is unknown | It couldn't be loaded. Check the server log |
| The block has no styles or doesn't respond to clicks | Check the browser console for errors |
| Only the content of the block is displayed | The block failed on this page. Open the page in the editor to see the error message |
