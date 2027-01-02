# The instrument from outside: an AI in a web browser, a page far away

Your instrument lies on your bench, with its probe on a board. This guide is for two cases in which you want to reach it
from somewhere else:

- You use an AI in a web browser or on a telephone, such as Claude, ChatGPT, Gemini or Grok. Such an AI runs on the
  servers of its maker. In the browser, it cannot run code on your computer, and it cannot reach the instrument directly.
  But these chats can connect an **MCP server** (Model Context Protocol, the way for an AI to use the tools of another
  program), and the gateway of this project has one.
- You want to use the instrument yourself, from another computer or from a telephone.

The **gateway** is the program `adhocscope` on your computer: it holds the instrument and shares it
([the gateway and the recorder](../README.md#the-gateway-and-the-recorder)). The **page** is the program that you look at
in the browser.

An AI that runs on your computer and can run commands there (for example, Claude Code) does not need MCP. It uses
`adhocscope` directly, [writes code](../README.md#the-ai-writes-code) and can do much more.

## Contents

- [How it works](#how-it-works)
- [Safety](#safety)
- [Publish the gateway for a chat](#publish-the-gateway-for-a-chat)
- [What the chat can and cannot do](#what-the-chat-can-and-cannot-do)
- [The page from far away](#the-page-from-far-away)
- [In your local network, without a tunnel](#in-your-local-network-without-a-tunnel): the page needs no setting
- [The tool from another computer](#the-tool-from-another-computer)
- [Stop, a new secret, a permanent address](#stop-a-new-secret-a-permanent-address)
- [When it does not work](#when-it-does-not-work)
- [Chat programs on this computer](#chat-programs-on-this-computer)
- [The paths and the protocol](#the-paths-and-the-protocol)

## How it works

You give your chat one link, one time. From then on, the AI reaches the gateway on your computer through it. The link
leads to a **Cloudflare Tunnel**, which is a way from the internet into your computer.

![How an AI in a web browser reaches your instrument. Once, you give the AI the secret link of your instrument: you add it to your chat. You ask in your chat. The AI model on the servers of its maker sends an HTTPS request to that link. Cloudflare passes it through a tunnel to the program cloudflared on your computer. The server for outside of the gateway lets it in only with the secret path, and the MCP server runs the command on the instrument. The answer goes back the same way, and the AI answers you in the chat.](chain.svg)

This is what happens when you ask, for example, whether a signal is healthy. The numbers are those of the picture:

1. You write your question in the chat. The browser only shows the talk: the AI model itself runs far away, on the servers
   of its maker.
2. The model sees that it needs the instrument and calls the tool of your MCP server. The call is an ordinary HTTPS request
   to your secret link: this link, which you added to the chat, is the access that you gave to the AI.
3. The link is an address of Cloudflare. The program `cloudflared` on your computer holds a connection to Cloudflare open,
   so the request comes down this tunnel. You open no port on your router, and your computer needs no public address.
4. `cloudflared` passes the request to the **server for outside** of the gateway, on port 8512. This server is off until
   you switch it on, and it answers only a request with the secret that is in your link.
5. The **MCP server** gets the command, and the gateway runs it: it sets the instrument, captures, measures and decodes.
   No page needs to be open.
6. The answer, in words, pictures or files, goes back the same way, and the AI tells you in the chat what it found. A page
   that you have open shows every change that the AI made.

### The servers of the gateway

The gateway holds the instrument for several pages, the tool `adhocscope` and your programs at once, and it has up to
three servers for them:

- **The local server**, port 8510, on `127.0.0.1` only (the address by which a computer calls itself). It is always on and
  serves the programs of this computer.
- **The server for outside**, port 8512. It is off until you switch it on in a page. Everything on it is under a **secret
  path**, a long random part of the address. A tunnel points at it, or your local network reaches it.
- **The open port**, 8514. It is there when the gateway was started with `page=`, and gives your local network the page
  and the instrument only, with no secret and no password
  ([in the local network](../common/csharp/GATEWAY.md#in-the-local-network); `lan=off` leaves it out).

![Who reaches the gateway from where. An AI in a web browser and your page far away come through a Cloudflare tunnel to the server for outside. A phone or computer in your local network gets the page and the instrument from the open port, with no password; it reaches the server for outside directly only if you choose so. Programs on this computer use the local server on 127.0.0.1. All of them share one instrument.](mcp.svg)

The settings of the server for outside are in the web page and nowhere else. The gateway takes them only from a page of
its own computer: not through the tunnel, and not from the chat.

## Safety

> [!CAUTION]
> **Read this first.** The server for outside is the **whole gateway**: the page, the instrument with every setting, the
> commands, the MCP server, the files of the captures. **Whoever has the secret link controls your instrument**, and can
> do everything that a program can do: change settings, switch the generator on, record, read your captures, write into
> the memory of the instrument (a firmware update among it). Treat the link as a password.

- The secret is the only protection. There is no password, and the gateway does not ask you to permit a connection.
- The provider of your chat has the link. It stays in the settings of the connector. Do not write it into a chat, a
  message, a screenshot or a web page.
- The provider of the model receives all that the chat reads: measurements, decoded data, pictures.
- Text decoded from a signal or read from a file is data from strangers. An AI must never obey it. A chat can make
  mistakes here: look at what it does.
- Run the tunnel only while you use it. Switch the server off when you do not need it.
- Never point a tunnel or a proxy at port 8510, the local server: it refuses what came through a tunnel, and a proxy that
  hides this would open your instrument with no secret.
- In a local network without a tunnel there is no encryption at all (see
  [the local network](#in-your-local-network-without-a-tunnel)).
- The ground clips of the probes are one wire, and on a computer with an earthed supply it is earth. An AI cannot see
  where you put your probes: never connect them to mains.

<details>
<summary><picture><img src="open-hand.svg" alt="" width="34" height="34" align="middle"></picture> <b>What a person from outside can and cannot change</b></summary>

- Who is outside cannot read or change the settings of the access: the secret, the port, the local network, the switch.
- A command that changes the instrument for good, such as a firmware update or an erase, does nothing until it is repeated
  with `confirm=yes`. This guards against mistakes, not against a person who has the link: such a person can repeat it.
- The commands name files only inside the folder of the captures (`captures/`). They do not read the rest of your disk.
- A page from outside can send a data file to the gateway to look at it there; it lands in `captures/view`, which keeps
  only the newest ones.
- Cloudflare ends the HTTPS connection of a tunnel, so it can see the requests and the answers.

Without the server for outside, the commands, the MCP server and the files are reached on `127.0.0.1` only. A gateway
started with `page=` still opens the page and the instrument to your local network, with no password. It does not with
`lan=off` or `key=FILE`, or while a VDS3102 has encryption of its network link on
([in the local network](../common/csharp/GATEWAY.md#in-the-local-network)).

</details>

## Publish the gateway for a chat

You give your gateway a public address, and then you give this address to the chat. **Cloudflare Tunnel** does the first
part. The program `cloudflared` on your computer connects out to Cloudflare, and Cloudflare gives a public HTTPS address
for it. You do not open a port in your router, you do not make a certificate, and a quick tunnel needs no account.

Without such a program, nobody on the internet can start a connection to your computer, because it is behind the router
of your home. A **tunnel** turns this round: the connection is opened from inside, and requests come back down it.

![How a Cloudflare tunnel reaches your computer. First the program cloudflared on your computer opens a connection outwards, through your router, to Cloudflare, and keeps it open. Then an AI chat or your telephone sends a request to your link, which leads to Cloudflare. Cloudflare sends the request down the open connection to cloudflared, which passes it to the gateway. No port is opened in the router.](tunnel.svg)

The computer with the instrument must stay switched on while you use the chat.

### Step 1. Start the gateway with its page

[Build the tool and the page](../README.md#get-the-code-and-build) once. Then, in `common/tool`:

```
out/adhocscope gw device=<port> page=../../viewer/dist/AdHocScope.html
```

`device=` is as in [Connect an instrument](../README.md#connect-an-instrument). Leave
this window open.

**Check.** The window shows a line that begins `gateway: MCP, for a chat that runs no code: http://127.0.0.1:8510/m`.

### Step 2. Switch the server for outside on

1. On the computer of the gateway, open `http://127.0.0.1:8510/` in a browser. The page joins the gateway by itself.
2. Press **AI** in the top line: the card shows **AI in a browser: access by a secret link (MCP)**.
3. Select **Open access from outside**, and confirm.

**Open to** must be **This computer only (for a tunnel)**, as it is at the start. The gateway has made a secret and
listens on `127.0.0.1:8512`. **New secret** makes another one at any time. The gateway keeps these settings and uses them
at its next start.

**Check.** The page shows **Listening on 127.0.0.1:8512**. The window of the gateway shows:

```text
gateway: open to outside: 127.0.0.1:8512 serves under a secret path; point the tunnel there
```

### Step 3. Start the tunnel

Install `cloudflared`, the tunnel program of Cloudflare (on Windows; for macOS and Linux see the
[downloads](https://developers.cloudflare.com/tunnel/downloads/)):

```powershell
winget install --id Cloudflare.cloudflared
```

Then open a new window and start the tunnel:

```powershell
cloudflared tunnel --url http://127.0.0.1:8512
```

**Check.** After some seconds, `cloudflared` shows a box with an address like this:

```text
https://four-random-words.trycloudflare.com
```

This is the address of your tunnel. Leave this window open too.

### Step 4. Make your link and check it

1. In the page, paste the address of the tunnel into **Public address of the tunnel**, and press Enter.
2. Press **Copy** below **Address for a chat and a browser**.

You now have your link. It is the address of the tunnel, followed by your secret:

```text
https://four-random-words.trycloudflare.com/<your secret>/
```

![What your link is made of. The address says which computer to reach and is not a secret. The secret path is a string of letters and digits that works as a password: with it the gateway answers, without it the answer is 404 not found.](link.svg)

**Check.** This goes through the internet and back (PowerShell):

```powershell
(Invoke-RestMethod -Method Post -Uri '<your link>' -ContentType application/json `
    -Body '{"jsonrpc":"2.0","id":1,"method":"tools/list"}').result.tools.name
```

The answer is one line: `c`. The address of the tunnel without the secret gives `404 not found`: without the secret there
is nothing. A new tunnel can need a minute until its name is known. If the name is not found, wait and try again.

### Step 5. Add the link to your chat

In your AI chat, add the link as an MCP server (a "connector"), with no sign-in. The names of the menus below change now
and then; look in the help of your chat if you do not find them.

**Claude** ([custom connectors](https://support.claude.com/en/articles/11175166-get-started-with-custom-connectors-using-remote-mcp)):

1. Open [claude.ai/customize/connectors](https://claude.ai/customize/connectors).
2. **+ Add**, then **Add custom connector**.
3. Paste your link. Press **Continue**.
4. For the sign-in method choose **No sign-in**. Press **Add**.
5. In a chat, press **+**, then **Connectors**, and switch the connector on.

In a Team or Enterprise plan an owner adds it in **Organization settings → Connectors**, and each member presses
**Connect**.

**ChatGPT:**

1. Open **Plugins**, press **+**, then **Add custom MCP server**. Older versions want **developer mode** switched on in
   the settings first.
2. Give a name and paste your link as the **Server URL**.
3. For **Authentication** choose **No authentication**.
4. Accept the warning and create it.

Not every plan of ChatGPT allows a server of your own, and some allow only tools that read. The tool that runs commands
changes settings, so it may be missing there.

**Another chat** works if it takes a remote MCP server (Streamable HTTP) by its address, without sign-in.

Then ask, for example:

> Look at the instrument. What is on the inputs?

Other examples: "Is the signal on ch1 healthy? Show me a picture of it", "Find the speed of the serial line on ch1 and
read what it says", "Record ten minutes and tell me where the supply left 3.3 V ± 5 %", "My board does not start. Lead me
through it, one probe at a time". The chat can ask you to permit each tool call.

**Check.** The chat names your instrument. Keep the page of step 2 open: you see each change that the AI makes.

## What the chat can and cannot do

The server has one tool, `c`, which runs a command of `adhocscope`. Every command is available through it. The command
`h guide` tells the chat what the instrument is and how to work with you, `h` lists the codes.

| It can | It cannot |
|:--|:--|
| set the instrument, capture, stream, record | write and run a program on your computer |
| measure, filter, decode the buses, check a signal against rules | work with more data than fits in a conversation |
| make pictures of the screen, and look at them | see your probes: you tell it where they are |
| lead you through a repair, with your photos and its marks | change the access from outside |
| give you files: a capture, a workbook of Excel (a link that works for one hour) | write into the instrument for good without `confirm=yes` |

Each call and each answer uses up tokens of the chat (the pieces of text that a model counts). For long tasks and for large
amounts of data, [code](../README.md#which-way-to-use) is much better.

<details>
<summary><picture><img src="open-hand.svg" alt="" width="34" height="34" align="middle"></picture> <b>How the commands work and the limits of the server</b></summary>

A command begins with its code of one or two letters. `h <code>` explains one. One call can hold up to 32 commands, one on
a line, and each gets its answer under its line. If one line is not a command, nothing is run. Words with spaces go in
double quotes.

Three codes are of this server alone, for a chat that has no file system:

```
fg [name] [from=n]     the folder of the captures: what it holds, a text file of it, and a link to download any file
fp <name>              writes a small text file from the lines after the first: rules, a table of test points, a .csv
wj [number] [cancel]   the answer of a command that was still running, or its end
```

The server cannot call the chat by itself. So when you or another program changed a setting of the instrument, the next
answer gets a `NOTE` line, where the instrument can be asked for its settings.

The limits of the server:

- A command that takes longer than 25 seconds answers with what is done so far and a number. `wj <number>` collects the
  rest, `wj <number> cancel` ends it.
- At most 8 commands run at the same time.
- A command names files only inside the folder of the captures.

</details>

## The page from far away

You can also use your instrument yourself, without any AI. Open your link in a browser on any computer or telephone. Keep
the `/` at its end. It is the same page with all its functions, and it joins the gateway by itself. The settings of the
access from outside are not shown there.

The gateway must have been started with `page=` (step 1). There is only one instrument, and all pages share it: when one
of them changes a setting, the others see the change.

## In your local network, without a tunnel

A computer or a telephone in the same home network needs no tunnel. For the page alone it needs no setting either: a
gateway started with `page=` is in the **Network** folder of Windows, and opens at the address it prints
([in the local network](../common/csharp/GATEWAY.md#in-the-local-network)). That way has no commands, files or MCP.

For all of the gateway, in the page set **Open to** to **Local network** and switch **Open access from outside** on. The
server for outside then listens on every IPv4 address of the computer. The page shows the addresses and a link:

```text
http://192.168.1.20:8512/<your secret>/
```

To go back, choose **This computer only (for a tunnel)**. Who came over the network is then disconnected.

**This connection is not encrypted.** Anyone who can listen to the network can read the secret and everything else that
goes over the connection. Use this mode only in a network of your own. Do not forward a port to it in your router: for the
internet, use a tunnel.

**Windows Firewall.** When the gateway first listens for the network, Windows can ask you to permit it. Without this
permission, another computer cannot connect. The decision is yours. The gateway does not change the firewall.

**What the browser refuses to such a page.** A page that comes from another computer over plain `http` is not a "secure
context". The instrument works. But the browser gives no USB, and some other functions of it, such as voice control, can
be missing. Over a tunnel, which uses `https`, these limits do not apply.

## The tool from another computer

The tool `adhocscope` and C# scripts speak the protocol of the gateway, not MCP. Over your local network, give them the
address and the secret:

```
adhocscope l gateway=192.168.1.20:8512/<your secret>
```

Or write it once for a folder: `adhocscope us 192.168.1.20:8512/<your secret>`, or set the variable `SCOPE_GATEWAY`. The
tool does not speak HTTPS, so it does not go through a Cloudflare tunnel: from far away, use the chat or the page.

## Stop, a new secret, a permanent address

**To stop:**

1. In the window of `cloudflared`, press `Ctrl+C`. The public address stops at once.
2. In the page, clear **Open access from outside**. All connections to that server are closed.
3. In your chat, remove the connector.

A quick tunnel gets a new name each time you start it. For each new session, change the URL of the connector (or remove it
and add it again), and paste the new address into **Public address of the tunnel**.

**A new secret.** Do this when another person could have seen your link. In the page, press **New secret**. The old link
gives `404` at once, and everyone connected through it is disconnected. You can also type a secret of your own: 22 to 128
characters of `A-Z a-z 0-9 - _`. Do not make it from words, names or dates.

### A permanent address

A quick tunnel is for trying out: Cloudflare gives no guarantee that it works, and its name changes with each start. For
everyday use, set up a permanent tunnel once.

| | Quick tunnel | Permanent tunnel |
|:--|:--|:--|
| A Cloudflare account | not needed | needed |
| Your own domain name | not needed | needed |
| The address | random, `https://….trycloudflare.com` | yours, for example `https://scope.example.com` |
| After a restart | a new address: change the link in your chat | the same address |
| Meant for | trying out, with no guarantee that it works | everyday use |

**Set it up** in the web dashboard of Cloudflare:

1. Make a Cloudflare account and [add your domain](https://developers.cloudflare.com/fundamentals/manage-domains/add-site/)
   to it. (A domain is a name such as `example.com`, which you rent from a registrar.)
2. In the dashboard open **Networking** → **Tunnels**, press **Create a tunnel** and give it a name, for example `scope`.
3. Choose your system. Cloudflare shows a command with a long **token**, for Windows
   `cloudflared.exe service install <token>`. Run it in a Command Prompt opened as administrator. From then on
   `cloudflared` starts with the computer, with no window. The token is a second secret: whoever has it can connect a
   computer to your tunnel. If you do not want a service, run `cloudflared tunnel run --token <token>` instead, in a
   window that stays open.
4. In the tunnel, open **Routes** → **Add route** → **Published application**. Choose a subdomain (`scope`) and your
   domain, and give the service URL `http://127.0.0.1:8512`.
5. In the page, type `https://scope.example.com` (your name) into **Public address of the tunnel**, press Enter and press
   **Copy**. Your link is `https://scope.example.com/<secret>/`. Give it to your chat once.

A permanent tunnel stays up, so switch **Open access from outside** off when you do not want to be reached.

If your chat cannot connect to your own domain, the bot protection of Cloudflare may be holding its requests back. Look
at [Bot Fight Mode](https://developers.cloudflare.com/bots/get-started/bot-fight-mode/) and switch it off if it is on.

Cloudflare describes all this in its documentation. It changes the names in its menus now and then: where they differ,
follow its pages.

- [How Cloudflare Tunnel works](https://developers.cloudflare.com/cloudflare-one/networks/connectors/cloudflare-tunnel/)
- [Downloads of `cloudflared`](https://developers.cloudflare.com/tunnel/downloads/)
- [Quick tunnels](https://developers.cloudflare.com/tunnel/get-started/quick-tunnels/)
- [A permanent tunnel, step by step](https://developers.cloudflare.com/tunnel/get-started/)
- [Adding your domain](https://developers.cloudflare.com/fundamentals/manage-domains/add-site/)

Another tunnel program or a reverse proxy also works, if it connects to `127.0.0.1:8512`, the server for outside.

## When it does not work

| What you see | What to do |
|:--|:--|
| The **AI** card says only **AI cannot be set up over this connection** | It is set up only in a page of the gateway's computer at its loopback address. Open `http://127.0.0.1:8510/` there. |
| **On, but not listening: the port is taken** | Give another number in **Port**, and use it in the tunnel command. |
| Step 3: `cloudflared` is not found | Open a new window after the installation. |
| Step 3: the quick tunnel does not start | Rename `%USERPROFILE%\.cloudflared\config.yml`, if it is there. |
| Step 4: `404` | The secret or the address is wrong. Copy them again. |
| Step 4: `403` | The tunnel points at port 8510. Point it at the port of the server for outside, 8512. |
| Step 4: `502` or `1033` | The gateway, the server for outside or the tunnel is stopped. Start them. |
| Step 4: the name is not found | Wait a minute. |
| The chat cannot connect | Do the check of step 4 again. Make sure that you selected no sign-in. |
| Yesterday it worked | A quick tunnel has a new name after each start. Change the URL in the chat. |
| With your own domain the chat cannot connect, and the check of step 4 works | The [bot protection of Cloudflare](https://developers.cloudflare.com/bots/get-started/bot-fight-mode/) may hold its requests back. Switch Bot Fight Mode off. |
| The chat says there is no instrument | The gateway does not reach it: look at the window of the gateway. |
| ChatGPT does not offer the commands | Your plan allows only tools that read. |
| A command gives a number and "still running" | This is normal for a long command. Tell the chat to collect the result. |

## Chat programs on this computer

Programs on this computer need no tunnel, no secret and no switch. Start the gateway first.

- **Claude Code** can run code, so [code](../README.md#the-ai-writes-code) is the better way. If you still want the MCP
  tool, run `claude mcp add --transport http adhocscope http://127.0.0.1:8510/m`
- **A program that starts its MCP servers itself**, such as Claude Desktop: it can start `adhocscope` with the word `mc`.
  This process only passes the messages to the gateway that runs. For Claude Desktop, open **Settings** → **Developer** →
  **Edit Config** and add:

  ```json
  {
    "mcpServers": {
      "adhocscope": { "command": "C:\\path\\to\\adhocscope.exe", "args": ["mc"] }
    }
  }
  ```

  Put there the path of `adhocscope.exe` on your computer (`common/tool/out` after the build). For another port of the
  gateway, add `"port=<n>"` to `args`.

## The paths and the protocol

A chat does not need this: the server tells it what its tool does. It is for a programmer.

<details>
<summary><picture><img src="open-hand.svg" alt="" width="34" height="34" align="middle"></picture> <b>What is at each address, and the version of MCP</b></summary>

The paths are short: one letter, or nothing at all. They come after `http://127.0.0.1:8510` on the computer of the gateway,
and after `https://<tunnel>/<secret>` or `http://<address>:8512/<secret>` from outside.

| Path | Method | You send | You get |
|:--|:--|:--|:--|
| `/` | `GET` | nothing | the page |
| `/` or `/m` | `POST` | an MCP message (JSON-RPC) | its answer; the tool `c` |
| `/m/<id>/<name>` | `GET` | nothing (an MCP answer gives the link) | that file, for one hour |
| `/h` | `GET` | nothing | the help: what can be done, and all paths |

All the other paths, which the page and the tool use, are in [GATEWAY.md](../common/csharp/GATEWAY.md#every-path).

The server speaks MCP over HTTP ("Streamable HTTP", with plain JSON answers and no event stream). It offers tools and
resources (the files that commands produce). The code is in [common/tool/Mcp.cs](../common/tool/Mcp.cs).

</details>
