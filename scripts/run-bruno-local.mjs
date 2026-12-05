#!/usr/bin/env node
// run-bruno-local — ejecuta la suite E2E de Bruno LOCAL en su orden canónico.
//
// Por qué existe (y por qué no es una línea de shell):
//   · Las carpetas llevan acentos (`2 - CATEGORÍAS`) y paréntesis; pasarlas por
//     la línea de comandos de PowerShell 5.1 las llega mordidas (mojibake) y la
//     suite entera falla por un nombre de carpeta.
//   · El orden importa: `0 - SETUP` primero y `90 - TEARDOWN` al final. El orden
//     alfabético pondría el 10 antes que el 2, así que se ordena NUMÉRICAMENTE.
//   · Se invoca la entrada real de Bruno (`bin/bru.js`) con `node`, sin shell:
//     los argumentos van en UTF-16 al sistema operativo, sin reinterpretación.
//   · Se pasa por CARPETA (no por fichero): así Bruno mantiene el contexto de
//     carpeta (`folder.bru`, auth heredada y el `seq` propio). Pasar ficheros
//     sueltos cambia el orden y rompe las dependencias entre peticiones
//     (probado: 404 en cascada).
//
// EXCLUSIÓN DE WEBSOCKETS (acordada en P7): la carpeta cuyas peticiones son
// todas `type: ws` NO se envía a la CLI porque Bruno 4.2.x las rechaza con
// `Unsupported protocol ws:` (limitación de la herramienta, no del producto).
// Siguen en la colección y su comportamiento real lo cubre la suite Automation,
// que usa el cliente WebSocket nativo de Node. Para verlas: `bru run` a mano.
//
// Uso:  node scripts/run-bruno-local.mjs [args extra de bru, p. ej. --reporter-json x.json]
// Exit: el código de salida de Bruno (0 = todo en verde).

import { readdirSync, readFileSync, statSync } from "node:fs";
import { join, dirname, basename } from "node:path";
import { fileURLToPath } from "node:url";
import { spawnSync } from "node:child_process";

const RAIZ = join(dirname(fileURLToPath(import.meta.url)), "..");
const COLECCION = join(RAIZ, "tests", "E2E", "Bruno-Local");
const BRU_JS = process.env.BRU_CLI_JS
  || "C:\\nvm4w\\nodejs\\node_modules\\@usebruno\\cli\\bin\\bru.js";
const ENV_FILE = "environments/TiendaApi__NET_-_Environment.json";

/** Peticiones (excluyendo folder.bru / collection.bru) de una carpeta. */
const peticionesDe = (dir) =>
  readdirSync(dir)
    .filter((n) => n.endsWith(".bru") && n !== "folder.bru" && n !== "collection.bru")
    .map((n) => join(dir, n));

/** ¿Todas las peticiones de la carpeta son `type: ws`? */
const esCarpetaSoloWs = (dir) => {
  const ficheros = peticionesDe(dir);
  if (ficheros.length === 0) return false;
  return ficheros.every((ruta) => /^\s*type:\s*ws\s*$/m.test(readFileSync(ruta, "utf8")));
};

// Carpetas numeradas en orden 0, 1, 2, … 17, 90 (SETUP → TEARDOWN).
const carpetas = readdirSync(COLECCION, { withFileTypes: true })
  .filter((e) => e.isDirectory() && /^\d/.test(e.name))
  .map((e) => e.name)
  .sort((a, b) => parseInt(a, 10) - parseInt(b, 10));

const [aEjecutar, excluidas] = [[], []];
for (const carpeta of carpetas) {
  if (esCarpetaSoloWs(join(COLECCION, carpeta))) excluidas.push(carpeta);
  else aEjecutar.push(carpeta);
}

if (aEjecutar.length === 0) {
  console.error("run-bruno-local: no hay carpetas numeradas en " + COLECCION);
  process.exit(1);
}

console.log("run-bruno-local: " + aEjecutar.length + " carpetas en orden:");
console.log("  " + aEjecutar.join(" · "));
for (const c of excluidas) console.log("  excluida (type: ws, no soportado por la CLI): " + c);

const args = [
  BRU_JS,
  "run",
  ...aEjecutar,
  "--env-file",
  ENV_FILE,
  "--delay",
  "250",
  // Argumentos extra (p. ej. --reporter-json salida.json) para diagnóstico.
  ...process.argv.slice(2),
];

const r = spawnSync(process.execPath, args, { cwd: COLECCION, stdio: "inherit" });
process.exit(r.status === null ? 1 : r.status);
