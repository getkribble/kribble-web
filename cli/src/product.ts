import product from '../../product.json' with { type: 'json' }
import npmPackage from '../npm-package.json' with { type: 'json' }

export const { name: PRODUCT_NAME, command: COMMAND, version: VERSION } = product
export const PACKAGE_NAME = npmPackage.name

/** The full name, such as KRIBBLE_TOKEN for "TOKEN". */
export function getEnvironmentVariable(name: string) {
  return `${COMMAND.toUpperCase()}_${name}`
}
